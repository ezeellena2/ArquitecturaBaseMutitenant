using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Purga física diaria de los mensajes terminados del outbox vencidos (30 días), consolidando antes su estado en cada
/// organización con <see cref="TenantJobRunner"/> y en Plataforma (KAN-63).
/// </summary>
internal sealed partial class OutboxRetentionWorker(
    IServiceScopeFactory scopeFactory,
    TenantJobRunner runner,
    TimeProvider timeProvider,
    ILogger<OutboxRetentionWorker> logger) : PeriodicWorker(TimeSpan.FromDays(1), timeProvider, logger)
{
    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var removed = 0;
        while (!ct.IsCancellationRequested)
        {
            OutboxRetentionPlan plan;
            await using (var planScope = scopeFactory.CreateAsyncScope())
            {
                var result = await planScope.ServiceProvider.GetRequiredService<IOutboxRetentionService>()
                    .PlanExpiredBatchAsync(ct);
                if (result.IsFailure)
                {
                    LogFailed(Logger, result.Error.Code);
                    break;
                }
                plan = result.Value;
            }
            if (plan.Items.Count == 0) break;

            var failedOrganizations = await ConsolidateOrganizationsAsync(plan, ct);
            Guid[] eligibleIds = [.. plan.Items
                .Where(item => !(item.TenantId is { } orgId && failedOrganizations.Contains(orgId))
                    && !(failedOrganizations.Count > 0 && item.TenantId is null && item.Channel == "whatsapp"))
                .Select(item => item.Id)];
            if (eligibleIds.Length == 0) break;

            await using var purgeScope = scopeFactory.CreateAsyncScope();
            var purged = await purgeScope.ServiceProvider.GetRequiredService<IOutboxRetentionService>()
                .PurgeBatchAsync(eligibleIds, ct);
            if (purged.IsFailure)
            {
                LogFailed(Logger, purged.Error.Code);
                break;
            }
            removed += purged.Value;
            if (purged.Value == 0) break;
        }
        if (removed > 0) LogRemoved(Logger, removed);
        return removed;
    }

    private async Task<HashSet<Guid>> ConsolidateOrganizationsAsync(OutboxRetentionPlan plan, CancellationToken ct)
    {
        var failed = new HashSet<Guid>();
        foreach (var organizationId in plan.OrganizationIds)
        {
            try
            {
                await runner.RunForTenantAsync(organizationId, async (services, token) =>
                {
                    var result = await services.GetRequiredService<IOutboxRetentionService>()
                        .ConsolidateOrganizationBatchAsync(organizationId, plan.Items, token);
                    if (result.IsFailure) throw new InvalidOperationException(result.Error.Code);
                }, ct);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                failed.Add(organizationId);
                LogOrganizationConsolidationFailed(Logger, exception.GetType().Name);
            }
        }
        return failed;
    }

    protected override Task RunIterationAsync(CancellationToken ct) => RunOnceAsync(ct);

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox retention removed {Count} expired messages")]
    private static partial void LogRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox retention organization consolidation failed: {Failure}")]
    private static partial void LogOrganizationConsolidationFailed(ILogger logger, string failure);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
