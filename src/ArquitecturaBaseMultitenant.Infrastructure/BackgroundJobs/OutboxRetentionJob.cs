using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Purga física diaria de los mensajes terminados del outbox vencidos (30 días), consolidando antes su estado en cada
/// organización con <see cref="TenantJobRunner"/> y en Plataforma (KAN-63 y ADR 0076 §5). Hangfire la ejecuta una vez
/// entre copias, y repetir un borrado con <c>SKIP LOCKED</c> durante la convivencia de versiones no hace daño. El cursor avanza
/// lote a lote: lo que una organización no pudo consolidar, o tiene tomado otra transacción, queda atrás sin frenar al resto y
/// se vuelve a ver en la corrida siguiente.
/// </summary>
internal sealed partial class OutboxRetentionJob(
    IServiceScopeFactory scopeFactory,
    TenantJobRunner runner,
    ILogger<OutboxRetentionJob> logger) : IScheduledJob
{
    public static string Id => "messaging.outbox-retention";

    public static string Function => "deliveries";
    public static ResourceManager Texts => WorkTexts.ResourceManager;
    public static string Cron => "30 3 * * *";

    internal async Task<int> PurgeOnceAsync(CancellationToken ct) =>
        checked((int)(await RunAsync(ct)).Affected.GetValueOrDefault());

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        var progress = new CleanupProgress();
        var removed = 0;
        var failedOrganizations = new HashSet<Guid>();
        RetentionCursor? after = null;
        TimeProvider clock;
        await using (var clockScope = scopeFactory.CreateAsyncScope())
            clock = clockScope.ServiceProvider.GetRequiredService<TimeProvider>();

        // Un lote por vuelta del carril: lo que no entra en el presupuesto queda para la corrida siguiente.
        CleanupLane batch = async token =>
        {
            OutboxRetentionPlan plan;
            await using (var planScope = scopeFactory.CreateAsyncScope())
            {
                var result = await planScope.ServiceProvider.GetRequiredService<IOutboxRetentionService>()
                    .PlanExpiredBatchAsync(after, token);
                if (result.IsFailure)
                {
                    LogFailed(logger, result.Error.Code);
                    return progress.StopFailed();
                }
                plan = result.Value;
            }
            after = plan.Next;

            var retained = await ConsolidateOrganizationsAsync(plan, failedOrganizations, token);
            Guid[] eligibleIds = [.. plan.Items.Select(item => item.Id).Where(id => !retained.Contains(id))];
            if (eligibleIds.Length > 0)
            {
                await using var purgeScope = scopeFactory.CreateAsyncScope();
                var purged = await purgeScope.ServiceProvider.GetRequiredService<IOutboxRetentionService>()
                    .PurgeBatchAsync(eligibleIds, token);
                if (purged.IsFailure)
                {
                    LogFailed(logger, purged.Error.Code);
                    return progress.StopFailed();
                }
                removed += purged.Value;
            }
            return after is not null;
        };
        var completed = await CleanupDrain.RunAsync(clock, [batch], ct);
        if (!completed) CleanupDrain.LogUnfinished(logger, Id);
        if (removed > 0) LogRemoved(logger, removed);
        return CleanupProgress.Result(progress.Failures + failedOrganizations.Count, !completed, removed);
    }

    /// <summary>
    /// Consolida cada organización del lote y devuelve las filas que no se borran: las de una que falla, o que ya falló en la vuelta.
    /// </summary>
    private async Task<HashSet<Guid>> ConsolidateOrganizationsAsync(OutboxRetentionPlan plan, HashSet<Guid> failedOrganizations,
        CancellationToken ct)
    {
        var retained = new HashSet<Guid>();
        foreach (var organization in plan.Organizations)
        {
            if (!failedOrganizations.Contains(organization.OrganizationId) && await TryConsolidateAsync(organization, plan.Items, ct))
                continue;
            failedOrganizations.Add(organization.OrganizationId);
            retained.UnionWith(organization.ItemIds);
        }
        return retained;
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
