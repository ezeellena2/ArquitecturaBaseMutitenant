using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Purga física diaria de los mensajes terminados del outbox vencidos (30 días), consolidando antes su estado en cada
/// organización con <see cref="TenantJobRunner"/> y en Plataforma (KAN-63). Corre una vez por día entre todas las copias
/// (<see cref="ExclusiveCycle"/>). Una organización que no puede consolidar retiene solo sus filas, por el resto de la vuelta,
/// y el lote siguiente sigue sin ellas. Lo mismo con las filas que otra transacción tiene tomadas (<c>SKIP LOCKED</c>): quedan
/// para la vuelta siguiente sin cortar esta.
/// </summary>
internal sealed partial class OutboxRetentionWorker(
    IServiceScopeFactory scopeFactory,
    TenantJobRunner runner,
    IExclusiveSlots slots,
    TimeProvider timeProvider,
    ILogger<OutboxRetentionWorker> logger) : PeriodicWorker(Period, timeProvider, logger)
{
    private static readonly TimeSpan Period = TimeSpan.FromDays(1);
    private readonly ExclusiveCycle _cycle = new(slots, "outbox-retention", 0x4F55_5442_5852_4554UL, Period, timeProvider);

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await _cycle.ReleaseAsync();
    }

    internal Task<bool> RunCycleAsync(CancellationToken ct) => _cycle.TryRunAsync(async token => (await PurgeAsync(token)).Completed, ct);

    internal async Task<int> RunOnceAsync(CancellationToken ct) => (await PurgeAsync(ct)).Removed;

    /// <summary>
    /// La vuelta. No terminó si un lote devolvió una falla: el ciclo se suelta y otra copia la retoma ese día. Las filas retenidas
    /// a propósito (de una organización que no pudo consolidar, o tomadas por otra transacción) no la dejan sin terminar.
    /// </summary>
    private async Task<(int Removed, bool Completed)> PurgeAsync(CancellationToken ct)
    {
        var removed = 0;
        var completed = true;
        var failedOrganizations = new HashSet<Guid>();
        var retained = new HashSet<Guid>();
        while (!ct.IsCancellationRequested)
        {
            OutboxRetentionPlan plan;
            await using (var planScope = scopeFactory.CreateAsyncScope())
            {
                var result = await planScope.ServiceProvider.GetRequiredService<IOutboxRetentionService>()
                    .PlanExpiredBatchAsync(retained, ct);
                if (result.IsFailure)
                {
                    LogFailed(Logger, result.Error.Code);
                    completed = false;
                    break;
                }
                plan = result.Value;
            }
            if (plan.Items.Count == 0) break;

            await ConsolidateOrganizationsAsync(plan, failedOrganizations, retained, ct);
            Guid[] eligibleIds = [.. plan.Items.Select(item => item.Id).Where(id => !retained.Contains(id))];
            // Todo el lote quedó retenido: el plan siguiente ya no lo trae.
            if (eligibleIds.Length == 0) continue;

            await using var purgeScope = scopeFactory.CreateAsyncScope();
            var purged = await purgeScope.ServiceProvider.GetRequiredService<IOutboxRetentionService>()
                .PurgeBatchAsync(eligibleIds, ct);
            if (purged.IsFailure)
            {
                LogFailed(Logger, purged.Error.Code);
                completed = false;
                break;
            }
            removed += purged.Value.Count;
            // Las que otra transacción tiene tomadas quedan para la vuelta siguiente; el plan sigue sin ellas.
            retained.UnionWith(eligibleIds.Except(purged.Value));
        }
        if (removed > 0) LogRemoved(Logger, removed);
        return (removed, completed);
    }

    /// <summary>Consolida cada organización del lote; las filas de una que falla, o que ya falló en la vuelta, quedan retenidas.</summary>
    private async Task ConsolidateOrganizationsAsync(OutboxRetentionPlan plan, HashSet<Guid> failedOrganizations, HashSet<Guid> retained,
        CancellationToken ct)
    {
        foreach (var organization in plan.Organizations)
        {
            if (!failedOrganizations.Contains(organization.OrganizationId) && await TryConsolidateAsync(organization, plan.Items, ct))
                continue;
            failedOrganizations.Add(organization.OrganizationId);
            retained.UnionWith(organization.ItemIds);
        }
    }

    private async Task<bool> TryConsolidateAsync(OutboxRetentionOrganization organization, IReadOnlyList<OutboxRetentionItem> batch,
        CancellationToken ct)
    {
        var itemIds = organization.ItemIds.ToHashSet();
        OutboxRetentionItem[] items = [.. batch.Where(item => itemIds.Contains(item.Id))];
        try
        {
            await runner.RunForTenantAsync(organization.OrganizationId, async (services, token) =>
            {
                var result = await services.GetRequiredService<IOutboxRetentionService>()
                    .ConsolidateOrganizationBatchAsync(organization.OrganizationId, items, token);
                if (result.IsFailure) throw new InvalidOperationException(result.Error.Code);
            }, ct);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            LogOrganizationConsolidationFailed(Logger, exception.GetType().Name);
            return false;
        }
    }

    protected override Task RunIterationAsync(CancellationToken ct) => RunCycleAsync(ct);

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox retention removed {Count} expired messages")]
    private static partial void LogRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox retention organization consolidation failed: {Failure}")]
    private static partial void LogOrganizationConsolidationFailed(ILogger logger, string failure);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
