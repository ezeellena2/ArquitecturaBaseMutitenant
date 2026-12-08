using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Purga física diaria de los mensajes terminados del outbox vencidos (30 días), consolidando antes su estado en cada
/// organización con <see cref="TenantJobRunner"/> y en Plataforma (KAN-63 y ADR 0076 §5). Hangfire la ejecuta una vez
/// entre copias, y repetir un borrado con <c>SKIP LOCKED</c> durante la convivencia de versiones no hace daño. Una
/// organización que no puede consolidar retiene solo sus filas por el resto de la vuelta, y el lote siguiente sigue sin ellas.
/// </summary>
internal sealed partial class OutboxRetentionJob(
    IServiceScopeFactory scopeFactory,
    TenantJobRunner runner,
    ILogger<OutboxRetentionJob> logger) : IScheduledJob
{
    public static string Id => "messaging.outbox-retention";

    public static string Cron => "30 3 * * *";

    public Task RunAsync(CancellationToken ct) => PurgeOnceAsync(ct);

    internal async Task<int> PurgeOnceAsync(CancellationToken ct)
    {
        var removed = 0;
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
                    LogFailed(logger, result.Error.Code);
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
                LogFailed(logger, purged.Error.Code);
                break;
            }
            removed += purged.Value.Count;
            // Las que otra transacción tiene tomadas quedan para la vuelta siguiente; el plan sigue sin ellas.
            retained.UnionWith(eligibleIds.Except(purged.Value));
        }
        if (removed > 0) LogRemoved(logger, removed);
        return removed;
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
            LogOrganizationConsolidationFailed(logger, exception.GetType().Name);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox retention removed {Count} expired messages")]
    private static partial void LogRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox retention organization consolidation failed: {Failure}")]
    private static partial void LogOrganizationConsolidationFailed(ILogger logger, string failure);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
