using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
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
    public static IReadOnlyList<ScheduledJobMode> AllowedModes { get; } = [ScheduledJobMode.Automatic, ScheduledJobMode.Paused];

    internal async Task<int> CleanupOnceAsync(CancellationToken ct) =>
        checked((int)(await RunAsync(ct)).Affected.GetValueOrDefault());

    public async Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
    {
        var progress = new CleanupProgress();
        CleanupLane keys = async ct =>
        {
            var removed = await store.CleanupExpiredAsync(ct);
            progress.Affected += removed;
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

        var completed = await CleanupDrain.RunScheduledAsync(clock, lanes, progress, logger, Id, cancellationToken);
        return progress.Finish(completed);

        async Task<IReadOnlyList<Guid>> FindTenantsAsync(IServiceProvider services, CancellationToken ct)
        {
            var found = await services.GetRequiredService<IDurableIdempotencyService>().ListTenantsWithExpiredAsync(ct);
            if (found.IsSuccess) return found.Value;
            progress.Failures++;
            return [];
        }

        async Task<bool> PurgeBatchAsync(IServiceProvider services, CancellationToken ct)
        {
            var purged = await services.GetRequiredService<IDurableIdempotencyService>()
                .PurgeExpiredBatchAsync(IdempotencyStore.CleanupBatchSize, ct);
            if (purged.IsFailure) return progress.StopFailed();
            progress.Affected += purged.Value;
            return purged.Value == IdempotencyStore.CleanupBatchSize;
        }
    }
}
