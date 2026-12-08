using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Retira una vez por hora las reservas idempotentes vencidas de <c>platform."IdempotencyKeys"</c> y los vínculos durables
/// vencidos de <c>tenant."DurableIdempotencyBindings"</c> (previo descubrimiento <c>SECURITY DEFINER</c>) y
/// <c>platform."PlatformDurableIdempotencyBindings"</c>, por lotes con <c>FOR UPDATE SKIP LOCKED</c> (ADR 0077 §3, KAN-457).
/// </summary>
public sealed class IdempotencyCleanupJob : IScheduledJob
{
    private readonly IIdempotencyStore store;
    private readonly IServiceScopeFactory? scopes;
    private readonly TenantJobRunner? runner;

    public IdempotencyCleanupJob(IIdempotencyStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        this.store = store;
    }

    [ActivatorUtilitiesConstructor]
    public IdempotencyCleanupJob(
        IIdempotencyStore store,
        IServiceScopeFactory scopes,
        TenantJobRunner runner)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(runner);
        this.store = store;
        this.scopes = scopes;
        this.runner = runner;
    }

    public static string Id => "idempotency.cleanup";

    public static string Cron => "40 * * * *";

    public Task RunAsync(CancellationToken cancellationToken) => CleanupOnceAsync(cancellationToken);

    internal async Task<int> CleanupOnceAsync(CancellationToken cancellationToken)
    {
        var deleted = await store.CleanupExpiredAsync(cancellationToken);
        if (scopes is null || runner is null)
        {
            return deleted;
        }

        IReadOnlyList<Guid> tenantIds;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var discovered = await discovery.ServiceProvider
                .GetRequiredService<IDurableIdempotencyService>()
                .ListTenantsWithExpiredAsync(cancellationToken);
            tenantIds = discovered.IsSuccess ? discovered.Value : [];
        }

        if (tenantIds.Count > 0)
        {
            await runner.RunAsync(
                tenantIds,
                async (services, ct) =>
                {
                    deleted += await PurgeScopeBatchesAsync(
                        services.GetRequiredService<IDurableIdempotencyService>(),
                        ct);
                },
                cancellationToken);
        }

        await using (var platformScope = scopes.CreateAsyncScope())
        {
            deleted += await PurgeScopeBatchesAsync(
                platformScope.ServiceProvider.GetRequiredService<IDurableIdempotencyService>(),
                cancellationToken);
        }

        return deleted;
    }

    private static async Task<int> PurgeScopeBatchesAsync(
        IDurableIdempotencyService service,
        CancellationToken cancellationToken)
    {
        var total = 0;
        for (var batch = 0; batch < IdempotencyStore.MaxCleanupBatches; batch++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var purged = await service.PurgeExpiredBatchAsync(IdempotencyStore.CleanupBatchSize, cancellationToken);
            if (purged.IsFailure)
            {
                break;
            }

            total += purged.Value;
            if (purged.Value < IdempotencyStore.CleanupBatchSize)
            {
                break;
            }
        }

        return total;
    }
}
