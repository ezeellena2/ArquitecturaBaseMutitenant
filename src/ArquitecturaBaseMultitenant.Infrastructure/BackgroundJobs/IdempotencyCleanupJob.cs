using System.Resources;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Retira una vez por día las reservas idempotentes vencidas de <c>platform."IdempotencyKeys"</c> y los vínculos durables
/// vencidos de <c>tenant."DurableIdempotencyBindings"</c> (previo descubrimiento <c>SECURITY DEFINER</c>) y
/// <c>platform."PlatformDurableIdempotencyBindings"</c>, por lotes con <c>FOR UPDATE SKIP LOCKED</c> (ADR 0077 §3, KAN-457):
/// un carril de <see cref="CleanupDrain"/> para las claves, uno para Plataforma y uno por organización.
/// </summary>
public sealed class IdempotencyCleanupJob(
    IIdempotencyStore store,
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    TimeProvider clock,
    ILogger<IdempotencyCleanupJob> logger) : IScheduledJob
{
    public static string Id => "idempotency.cleanup";

    public static string Function => "limits";
    public static ResourceManager Texts => WorkTexts.ResourceManager;
    public static string Cron => "35 3 * * *";

    public Task RunAsync(CancellationToken cancellationToken) => CleanupOnceAsync(cancellationToken);

    internal async Task<int> CleanupOnceAsync(CancellationToken cancellationToken)
    {
        var deleted = 0;
        CleanupLane keys = async ct =>
        {
            var removed = await store.CleanupExpiredAsync(ct);
            deleted += removed;
            return removed != 0;
        };
        CleanupLane platform = async ct =>
        {
            await using var scope = scopes.CreateAsyncScope();
            return await PurgeBatchAsync(scope.ServiceProvider, ct);
        };
        CleanupLane[] lanes =
        [
            keys,
            platform,
            .. await runner.DiscoverLanesAsync(FindTenantsAsync, PurgeBatchAsync, cancellationToken),
        ];

        if (!await CleanupDrain.RunAllAsync(clock, lanes,
            exception => ExceptionLog.Write(logger, nameof(IdempotencyCleanupJob), exception), cancellationToken))
            CleanupDrain.LogUnfinished(logger, Id);
        return deleted;

        static async Task<IReadOnlyList<Guid>> FindTenantsAsync(IServiceProvider services, CancellationToken ct)
        {
            var found = await services.GetRequiredService<IDurableIdempotencyService>().ListTenantsWithExpiredAsync(ct);
            return found.IsSuccess ? found.Value : [];
        }

        async Task<bool> PurgeBatchAsync(IServiceProvider services, CancellationToken ct)
        {
            var purged = await services.GetRequiredService<IDurableIdempotencyService>()
                .PurgeExpiredBatchAsync(IdempotencyStore.CleanupBatchSize, ct);
            if (purged.IsFailure) return false;
            deleted += purged.Value;
            return purged.Value == IdempotencyStore.CleanupBatchSize;
        }
    }
}
