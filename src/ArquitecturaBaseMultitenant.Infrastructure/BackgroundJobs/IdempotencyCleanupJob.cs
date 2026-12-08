using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>Retira una vez por hora las reservas idempotentes vencidas por lotes con <c>FOR UPDATE SKIP LOCKED</c>.</summary>
public sealed class IdempotencyCleanupJob(IIdempotencyStore store) : IScheduledJob
{
    public static string Id => "idempotency.cleanup";

    public static string Cron => "40 * * * *";

    public Task RunAsync(CancellationToken cancellationToken) => CleanupOnceAsync(cancellationToken);

    internal Task<int> CleanupOnceAsync(CancellationToken cancellationToken) =>
        store.CleanupExpiredAsync(cancellationToken);
}
