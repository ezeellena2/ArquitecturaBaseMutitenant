using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.Logging;
namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention;

/// <summary>
/// La privacidad sigue con el canal apagado. Una vez por día vacía la copia global de la entrada vencida y el contenido vencido de
/// los chats (272): los de cada organización, también de una suspendida o cerrada, uno por vez en su propio alcance con
/// <see cref="TenantJobRunner"/> (sin un rol que saltee el aislamiento), y los del número de Plataforma. Cada lote va en su
/// transacción y toma solo filas libres (<c>SKIP LOCKED</c>), y la vuelta corre una vez por día entre todas las copias
/// (<see cref="ExclusiveCycle"/>). Una organización que falla no frena a las demás: antes de borrar los mensajes vencidos, retiene
/// solo los suyos por el resto de la vuelta, y el lote siguiente sigue sin ellos. Lo mismo con las filas que otra transacción tiene
/// tomadas: quedan para la vuelta siguiente sin cortar esta. Lo que la cola todavía tiene que procesar no se borra: pierde el texto.
/// </summary>
internal sealed partial class WhatsAppMessageRetentionWorker(IServiceScopeFactory scopes, TenantJobRunner runner, IExclusiveSlots slots,
    TimeProvider clock, ILogger<WhatsAppMessageRetentionWorker> logger) : PeriodicWorker(Period, clock, logger)
{
    private static readonly TimeSpan Period = TimeSpan.FromDays(1);
    /// <summary>Los trabajos globales que vacían lo vencido lote por lote, después de purgar los mensajes.</summary>
    private static readonly Func<IWhatsAppMessageRetentionService, CancellationToken, Task<Result<int>>>[] Drains =
    [
        (retention, token) => retention.ClearExpiredTextsAsync(token),
        (retention, token) => retention.PurgeExpiredQuotaIpsAsync(token),
        (retention, token) => retention.ClearExpiredPlatformChatsAsync(token),
    ];
    private readonly ExclusiveCycle _cycle = new(slots, "whatsapp-message-retention", 0x5741_4D53_4752_4554UL, Period, clock);

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await _cycle.ReleaseAsync();
    }

    internal Task<bool> RunCycleAsync(CancellationToken ct) => _cycle.TryRunAsync(async token => (await RunAsync(token)).Completed, ct);

    internal async Task<int> RunOnceAsync(CancellationToken ct) => (await RunAsync(ct)).Cleared;

    /// <summary>
    /// La vuelta. No terminó si un lote global devolvió una falla: el ciclo se suelta y otra copia la retoma ese día. Lo retenido a
    /// propósito (una organización que falla, filas tomadas por otra transacción) no la deja sin terminar.
    /// </summary>
    private async Task<(int Cleared, bool Completed)> RunAsync(CancellationToken ct)
    {
        var (total, completed) = await PurgeMessagesAsync(ct);
        foreach (var drain in Drains)
        {
            var (cleared, drained) = await DrainAsync(drain, ct);
            total += cleared;
            completed &= drained;
        }
        var organizations = 0;
        await runner.RunBusinessesAsync(async (services, token) => organizations += await PurgeOrganizationAsync(services, token), ct);
        total += organizations;
        if (total != 0) LogCleared(Logger, total);
        return (total, completed);
    }

    private async Task<(int Total, bool Completed)> PurgeMessagesAsync(CancellationToken ct)
    {
        var total = 0;
        var failedOrganizations = new HashSet<Guid>();
        var retained = new HashSet<Guid>();
        while (!ct.IsCancellationRequested)
        {
            WhatsAppExpiredMessagesPlan plan;
            await using (var planScope = scopes.CreateAsyncScope())
            {
                var result = await planScope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>()
                    .PlanExpiredMessagesAsync(retained, ct);
                if (result.IsFailure) { LogFailed(Logger, result.Error.Code); return (total, false); }
                plan = result.Value;
            }
            if (plan.MessageIds.Count == 0) break;
            foreach (var organization in plan.Organizations)
            {
                if (!failedOrganizations.Contains(organization.OrganizationId) && await TryConsolidateAsync(organization, ct)) continue;
                failedOrganizations.Add(organization.OrganizationId);
                retained.UnionWith(organization.MessageIds);
            }
            Guid[] purgeable = [.. plan.MessageIds.Where(id => !retained.Contains(id))];
            // Todo el lote quedó retenido: el plan siguiente ya no lo trae.
            if (purgeable.Length == 0) continue;
            await using var purgeScope = scopes.CreateAsyncScope();
            var purged = await purgeScope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>()
                .PurgeExpiredMessagesAsync(purgeable, ct);
            if (purged.IsFailure) { LogFailed(Logger, purged.Error.Code); return (total, false); }
            total += purged.Value.Count;
            // Las que otra transacción tiene tomadas (SKIP LOCKED) quedan para la vuelta siguiente; el plan sigue sin ellas.
            retained.UnionWith(purgeable.Except(purged.Value));
        }
        return (total, true);
    }

    /// <summary>
    /// Un trabajo de la retención, lote por lote y cada uno en su scope, hasta que no queda nada vencido (terminó) o un lote falla.
    /// </summary>
    private async Task<(int Total, bool Completed)> DrainAsync(Func<IWhatsAppMessageRetentionService, CancellationToken, Task<Result<int>>> batch,
        CancellationToken ct)
    {
        var total = 0;
        while (!ct.IsCancellationRequested)
        {
            await using var scope = scopes.CreateAsyncScope();
            if (await BatchAsync(batch(scope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>(), ct)) is not { } cleared)
                return (total, false);
            if (cleared == 0) break;
            total += cleared;
        }
        return (total, true);
    }

    private async Task<bool> TryConsolidateAsync(WhatsAppExpiredOrganizationMessages organization, CancellationToken ct)
    {
        try
        {
            await runner.RunForTenantAsync(organization.OrganizationId, async (services, token) =>
            {
                var result = await services.GetRequiredService<IWhatsAppMessageRetentionService>()
                    .ConsolidateOrganizationMessagesAsync(organization.OutboxMessageIds, token);
                if (result.IsFailure) throw new InvalidOperationException(result.Error.Code);
            }, ct);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            ExceptionLog.Write(Logger, nameof(WhatsAppMessageRetentionWorker), exception);
            return false;
        }
    }

    /// <summary>Los chats de la organización del scope, lote por lote hasta que no queda nada vencido.</summary>
    internal async Task<int> PurgeOrganizationAsync(IServiceProvider services, CancellationToken ct)
    {
        var total = 0;
        try
        {
            var retention = services.GetRequiredService<IWhatsAppMessageRetentionService>();
            while (!ct.IsCancellationRequested && await BatchAsync(retention.ClearExpiredOrganizationChatsAsync(ct)) is > 0 and var cleared)
                total += cleared;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception exception) { ExceptionLog.Write(Logger, nameof(WhatsAppMessageRetentionWorker), exception); }
        return total;
    }

    /// <summary>Lo que borró el lote, o null si falló (queda en el log con su código).</summary>
    private async Task<int?> BatchAsync(Task<Result<int>> batch)
    {
        var result = await batch;
        if (result.IsSuccess) return result.Value;
        LogFailed(Logger, result.Error.Code);
        return null;
    }

    protected override Task RunIterationAsync(CancellationToken ct) => RunCycleAsync(ct);
    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp retention cleared {Count} expired items")]
    private static partial void LogCleared(ILogger logger, int count);
    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
