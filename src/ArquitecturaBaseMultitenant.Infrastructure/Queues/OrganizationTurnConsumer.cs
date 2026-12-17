using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// El turno de una organización en su cola (ADR 0080 §2): corre ya dentro del alcance del mensaje (<see cref="QueuedMessageRunner"/>).
/// Primero toma la marca del turno vigente de la organización (<see cref="OrganizationTurnQueue"/>): si es de otro turno, este
/// es de más y termina sin trabajar ni volver a encolar (un turno de la versión anterior, sin id, solo trabaja si no hay
/// marca). Después toma el lugar <c>turn:&lt;cola&gt;:&lt;mensaje&gt;[:&lt;carril&gt;]</c> entre copias. Si otro lo tiene,
/// conserva la marca de PostgreSQL para la reentrega o suelta la de Redis. Con el lugar, reclama y procesa ítems hasta el tope de cantidad o
/// de tiempo; un ítem que falla se anota en su fila con la espera que declara el mensaje y el tramo sigue. Suelta el lugar.
/// La transacción de relevo libera la marca y encola el siguiente turno: al final de la cola si queda algo vencido, o agendado
/// para el próximo vencimiento. Si el tramo lanza, la marca queda: el reintento del mismo sobre la vuelve a tomar. Cada ítem se
/// procesa y anota en su propio scope, en la misma organización (como lo hacía su sobre por ítem): lo que cargó uno no llega al
/// siguiente, aunque sean de la misma respuesta.
/// </summary>
internal sealed partial class OrganizationTurnConsumer<TTurn>(
    IOrganizationTurnWork<TTurn> work,
    OrganizationTurnQueue turns,
    IExclusiveSlots slots,
    QueuedMessageCatalog catalog,
    OrganizationTurnMetrics metrics,
    TenantJobRunner tenants,
    TimeProvider clock,
    ILogger<OrganizationTurnConsumer<TTurn>> logger) : IQueuedMessageConsumer<TTurn>
    where TTurn : class, IOrganizationTurnMessage
{
    /// <summary>El holder del lugar de Plataforma, que no tiene organización.</summary>
    internal static readonly Guid PlatformHolder = Guid.Empty;

    /// <summary>
    /// El lugar de la organización para este mensaje de turno en su cola. Es por mensaje: en una cola con dos mensajes de turno,
    /// el de uno no deja sin lugar al otro, que lo perdería hasta el rescate.
    /// </summary>
    internal static string SlotScope(QueuedMessageDefinition definition, int lane = 0) =>
        "turn:" + definition.Queue + ":" + definition.Identity
        + (lane == 0 ? string.Empty : ":" + VersionWireFormatter.Format(lane));

    public async Task<Result> ConsumeAsync(TTurn message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var definition = catalog.GetRequired(typeof(TTurn));
        var fairness = definition.Fairness is { Kind: QueuedMessageFairnessKind.PerOrganizationTurn } declared
            ? declared
            : throw new InvalidOperationException($"Queued message '{definition.Identity}' is not a per-organization turn.");

        // Un turno de la versión anterior no trae id: toma la marca con uno propio solo si no hay otro vigente (0060).
        var turnId = message.TurnId ?? Guid.NewGuid();
        var (held, durable) = await turns.TryHoldAsync(message, turnId, definition.EffectiveExecutionTimeout, ct);
        if (!held)
        {
            metrics.Superseded(definition.Queue);
            return Result.Success();
        }

        int processed;
        DateTime? emptyClaimAtUtc;
        try
        {
            await using (var slot = await slots.TryTakeAsync(SlotScope(definition, message.Lane), message.TenantId ?? PlatformHolder, ct))
            {
                if (slot is null)
                {
                    // Ceder la marca acá dejaría al dueño sin posibilidad de entregar el relevo.
                    metrics.Skipped(definition.Queue);
                    if (durable) throw new InvalidOperationException("The organization turn slot is still occupied.");
                    await turns.ReleaseAsync(message, turnId, ct);
                    return Result.Success();
                }

                using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, slot.LeaseLost);
                (processed, emptyClaimAtUtc) = await RunStretchAsync(message, definition, fairness, budget.Token, ct);
            }
            await RequeueAsync(message, turnId, definition, emptyClaimAtUtc, ct);
        }
        catch when (message.TurnId is null)
        {
            // Un turno de la versión anterior tomó la marca con un id que su reintento no conoce: la suelta para que el
            // reintento pueda tomarla. Uno con id la conserva, porque su reintento trae el mismo.
            await turns.ReleaseAsync(message, turnId, CancellationToken.None);
            throw;
        }

        metrics.Worked(definition.Queue, processed);
        return Result.Success();
    }

    private async Task<(int Processed, DateTime? EmptyClaimAtUtc)> RunStretchAsync(TTurn message, QueuedMessageDefinition definition, QueuedMessageFairness fairness,
        CancellationToken budget, CancellationToken ct)
    {
        var deadline = clock.GetUtcNow() + fairness.MaxTurnDuration;
        var processed = 0;
        while (processed < fairness.MaxItemsPerTurn && clock.GetUtcNow() < deadline && !budget.IsCancellationRequested)
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            // Mientras se procesa, el ítem no vence para nadie más; si la copia se cae, vuelve solo pasado el plazo del consumidor.
            var item = await work.ClaimNextDueAsync(nowUtc, nowUtc + definition.EffectiveExecutionTimeout, budget);
            if (item is null) return (processed, processed == 0 ? nowUtc : null);

            var leaseLost = false;
            await RunItemAsync(message, definition, async itemWork =>
            {
                OrganizationTurnItemOutcome outcome;
                try
                {
                    outcome = await itemWork.ProcessAsync(message, item, budget);
                }
                catch (OperationCanceledException) when (budget.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                    // Se perdió el lugar: el ítem reclamado vuelve a vencer solo y lo retoma el próximo turno.
                    LogLeaseLost(logger, definition.Identity);
                    leaseLost = true;
                    return;
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogItemFailed(logger, definition.Identity, exception.GetType().Name);
                    outcome = OrganizationTurnItemOutcome.RetryLater;
                }

                if (outcome == OrganizationTurnItemOutcome.RetryLater)
                {
                    var attempts = item.Attempts + 1;
                    var next = fairness.NextAttemptAtUtc(attempts, clock.GetUtcNow().UtcDateTime);
                    await itemWork.RecordRetryAsync(message, item, next, ct);
                    metrics.ItemRetried(definition.Queue, exhausted: next is null);
                }
            }, ct);
            if (leaseLost) break;

            processed++;
        }

        return (processed, null);
    }

    /// <summary>
    /// Corre <paramref name="run"/> con el trabajo resuelto en un scope propio de la organización del turno, con su clase si el
    /// mensaje la exige (<see cref="QueuedMessageDefinition.ResolvesTenantKind"/>), igual que el ejecutor de la cola.
    /// </summary>
    private Task<Result> RunItemAsync(TTurn message, QueuedMessageDefinition definition, Func<IOrganizationTurnWork<TTurn>, Task> run,
        CancellationToken ct)
    {
        async Task<Result> Job(IServiceProvider services, CancellationToken _)
        {
            await run(services.GetRequiredService<IOrganizationTurnWork<TTurn>>());
            return Result.Success();
        }

        return definition.ResolvesTenantKind
            ? tenants.RunInResolvedScopeAsync(message.TenantId, Job, ct)
            : tenants.RunInScopeAsync(message.TenantId, Job, ct);
    }

    private async Task RequeueAsync(TTurn message, Guid turnId, QueuedMessageDefinition definition,
        DateTime? emptyClaimAtUtc, CancellationToken ct)
    {
        TimeSpan DelayUntil(DateTime dueAtUtc)
        {
            // SKIP LOCKED no encontró ninguna fila, pero ya había trabajo vencido al reclamar.
            // Abortar el relevo conserva el presupuesto del sobre. Un sucesor inmediato lo reiniciaría.
            if (emptyClaimAtUtc is { } cutoffUtc && dueAtUtc <= cutoffUtc)
                throw new InvalidOperationException("Due work could not be claimed by the organization turn.");

            var wait = dueAtUtc - clock.GetUtcNow().UtcDateTime;
            return wait > TimeSpan.Zero ? wait : TimeSpan.Zero;
        }

        if (await work.RequeueIfPendingAsync(message, turnId, DelayUntil, ct) is { } delay)
            metrics.Requeued(definition.Queue, scheduled: delay > TimeSpan.Zero);
    }

    [LoggerMessage(
        EventId = 7121,
        Level = LogLevel.Warning,
        Message = "An item of the turn '{MessageIdentity}' failed with {ExceptionType}; it is recorded for a later attempt.")]
    private static partial void LogItemFailed(ILogger logger, string messageIdentity, string exceptionType);

    [LoggerMessage(
        EventId = 7122,
        Level = LogLevel.Warning,
        Message = "The turn '{MessageIdentity}' lost its slot; the claimed item becomes due again on its own.")]
    private static partial void LogLeaseLost(ILogger logger, string messageIdentity);
}
