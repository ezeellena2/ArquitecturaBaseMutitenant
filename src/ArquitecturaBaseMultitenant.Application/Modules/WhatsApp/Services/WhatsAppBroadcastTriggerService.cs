using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Saca de la cola lo que no puede salir y manda las tandas que tocan, de una difusión (<see cref="TriggerWhatsAppBroadcast"/>) o de todas
/// las de la organización (<see cref="CheckWhatsAppBroadcasts"/>). Trabaja un tramo: si queda más, sigue otro aviso al final de la cola, así
/// una difusión larga no tapa a las demás organizaciones. Repetir un aviso no repite un envío: cada tanda pasa a sus destinatarios de
/// pendientes a encolados en la misma transacción que sus mensajes.
/// </summary>
internal sealed class WhatsAppBroadcastTriggerService(
    IWhatsAppBroadcastDispatchService dispatch,
    WhatsAppBroadcastTriggerIssuer triggers,
    IWhatsAppBroadcastReader broadcasts,
    IWhatsAppChannelReader channels,
    ITenantScope organizations,
    IMessageQueue queue,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<WhatsAppBroadcastTriggerService> logger) : IWhatsAppBroadcastTriggerService
{
    private const int MaxBatchesPerRun = 20;

    /// <summary>Las organizaciones que reparte una señal. Si la página sale llena, sigue otra desde la última.</summary>
    internal const int PageSize = 100;

    /// <summary>Hasta cuándo empieza otra tanda: la última termina dentro del plazo del mensaje, que es el doble.</summary>
    private static readonly TimeSpan RunBudget = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Lo que puede seguir atendiendo la versión anterior durante un despliegue. Lo que ella deje sin aviso se mira una vez más, cuando ya no
    /// queda ninguna de sus copias (ADR 0060).
    /// </summary>
    private static readonly TimeSpan PreviousVersionMargin = TimeSpan.FromHours(1);

    public Task<Result> ConsumeAsync(TriggerWhatsAppBroadcast message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "TriggerWhatsAppBroadcast", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            return AdvanceAsync(message, cancellationToken);
        });

    public Task<Result> ConsumeAsync(CheckWhatsAppBroadcasts message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "CheckWhatsAppBroadcasts", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            if (message.Rearm) return await RearmAsync(cancellationToken);
            var started = await dispatch.StartReviewAsync(message, cancellationToken);
            if (started.IsFailure) return started.Error;
            return started.Value ? await AdvanceAsync(null, cancellationToken) : Result.Success();
        });

    public Task<Result> ConsumeAsync(RecheckWhatsAppBroadcasts message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RecheckWhatsAppBroadcasts", () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            return message.OrganizationId is { } organizationId
                ? WakeAsync([organizationId], rearm: false, cancellationToken)
                : ShareAsync(message, cancellationToken);
        });

    public Task<Result> RequestReviewAsync(CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync(logger, clock, "RequestWhatsAppBroadcastReview", () =>
            SaveAsync(ct => triggers.ReviewAsync(ct, WhatsAppBroadcastTriggerIssuer.BurstDelay), cancellationToken));

    public Task<Result> RequestRecoveryAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "RecoverWhatsAppBroadcasts", () => SaveAsync(async ct =>
        {
            await queue.SendAsync(new RecheckWhatsAppBroadcasts(), ct);
            await queue.SendAsync(new RecheckWhatsAppBroadcasts(), PreviousVersionMargin, ct);
        }, cancellationToken));

    private async Task<Result> AdvanceAsync(TriggerWhatsAppBroadcast? trigger, CancellationToken ct)
    {
        var startedAt = clock.GetTimestamp();
        var withdrawn = await RepeatAsync(() => dispatch.PauseNextAsync(ct, trigger), startedAt);
        if (withdrawn.IsFailure) return withdrawn.Error;
        // El cierre no manda nada: solo saca lo que ya no puede salir.
        var sent = trigger is { Closing: true } ? false : await RepeatAsync(() => dispatch.DispatchNextAsync(ct, trigger), startedAt);
        if (sent.IsFailure) return sent.Error;
        if (!withdrawn.Value && !sent.Value) return Result.Success();
        return await SaveAsync(token => trigger is null
            ? triggers.ReviewAsync(token)
            : triggers.ScheduleAtAsync(trigger with { LimitFailures = 0 }, null, token), ct);
    }

    /// <summary>True si se terminó el tramo y puede quedar más.</summary>
    private async Task<Result<bool>> RepeatAsync(Func<Task<Result<bool>>> step, long startedAt)
    {
        for (var batch = 0; batch < MaxBatchesPerRun && clock.GetElapsedTime(startedAt) < RunBudget; batch++)
        {
            var advanced = await step();
            if (advanced.IsFailure || !advanced.Value) return advanced;
        }
        return true;
    }

    private async Task<Result> ShareAsync(RecheckWhatsAppBroadcasts message, CancellationToken ct)
    {
        var page = await channels.ListOrganizationsWithOpenBroadcastsAsync(message.After, PageSize, ct);
        // Plataforma confirma la señal de la página siguiente antes de entrar en otra organización.
        if (page.Count == PageSize)
        {
            var next = await SaveAsync(token => queue.SendAsync(message with { After = page[^1] }, token), ct);
            if (next.IsFailure) return next;
        }
        return await WakeAsync(page, rearm: true, ct);
    }

    /// <summary>Le deja a cada organización su señal, en su alcance y con su propia transacción. Repetirla solo la mira otra vez.</summary>
    private async Task<Result> WakeAsync(IReadOnlyList<Guid> organizationIds, bool rearm, CancellationToken ct)
    {
        foreach (var organizationId in organizationIds)
        {
            using var organization = organizations.Enter(organizationId);
            var requested = await dispatch.RequestReviewAsync(rearm, ct);
            if (requested.IsFailure) return requested;
        }
        return Result.Success();
    }

    /// <summary>
    /// El inicio y el cierre de cada una, con la vigencia de hoy, y la revisión de la organización. El mismo aviso para la misma fecha lejana se
    /// guarda una vez, y repetido no manda de más: cada uno vuelve a mirar cómo está todo.
    /// </summary>
    private async Task<Result> RearmAsync(CancellationToken ct)
    {
        var open = await broadcasts.ListOpenAsync(ct);
        return await SaveAsync(async token =>
        {
            foreach (var broadcast in open) await triggers.RearmAsync(broadcast, token);
            await triggers.ReviewAsync(token);
        }, ct);
    }

    private Task<Result> SaveAsync(Func<CancellationToken, Task> send, CancellationToken ct) =>
        unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await send(token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, ct);
}
