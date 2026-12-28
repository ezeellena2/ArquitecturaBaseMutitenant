using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Registra una corrida y cierra solo las ejecuciones iniciadas que todavía no tienen final.</summary>
public interface IScheduledJobRunRepository
{
    Task<long> NextNumberAsync(CancellationToken ct);
    void Add(ScheduledJobRun run);
    Task<ScheduledJobRun?> GetOpenAsync(long number, CancellationToken ct);
    Task InterruptOpenAsync(string jobId, DateTime nowUtc, CancellationToken ct);
    Task DeleteExpiredAsync(DateTime beforeUtc, int batchSize, CancellationToken ct);
}
