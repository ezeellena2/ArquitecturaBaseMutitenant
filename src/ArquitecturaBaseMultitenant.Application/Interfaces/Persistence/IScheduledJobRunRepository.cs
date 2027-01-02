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

    /// <summary>El pedido a mano que todavía no empezó. Hay a lo sumo uno por trabajo.</summary>
    Task<ScheduledJobRun?> GetRequestedAsync(string jobId, CancellationToken ct);

    /// <summary>La corrida iniciada que no tiene final. Puede haber quedado así por una copia que se apagó.</summary>
    Task<long?> FindRunningAsync(string jobId, CancellationToken ct);

    /// <summary>El comienzo de la última que terminó por su cuenta. Una cortada no cuenta: su turno sigue pendiente.</summary>
    Task<DateTime?> FindLastStartAsync(string jobId, CancellationToken ct);

    /// <summary>Quién hizo el pedido pendiente, según su evento de auditoría.</summary>
    Task<ScheduledJobRequester?> FindRequesterAsync(string jobId, CancellationToken ct);

    Task<string?> FindRequestedJobAsync(long number, CancellationToken ct);
}

public sealed record ScheduledJobRequester(Guid SecurityEventId, Guid OperatorId);
