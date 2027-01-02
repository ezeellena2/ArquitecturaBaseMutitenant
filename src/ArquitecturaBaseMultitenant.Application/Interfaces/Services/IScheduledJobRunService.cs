using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Historial global del calendario. Los límites de cada escritura son independientes del trabajo registrado.</summary>
public interface IScheduledJobRunService
{
    /// <summary>Anota la vuelta y dice si le toca correr: con un pedido vigente, o con un turno pendiente del horario guardado.</summary>
    Task<Result<ScheduledJobStart>> StartAsync(string jobId, CancellationToken ct);

    Task<Result> FinishAsync(long number, ScheduledJobResult result, CancellationToken ct);

    /// <summary>Si no se pudo anotar, un trabajo con horario guardado corre igual solo cuando sigue en automático.</summary>
    Task<Result<bool>> CanRunUnrecordedAsync(string jobId, CancellationToken ct);
}

/// <summary>Con un motivo, la vuelta quedó omitida y el trabajo no corre.</summary>
public sealed record ScheduledJobStart(long Number, JobRunReason? SkipReason);
