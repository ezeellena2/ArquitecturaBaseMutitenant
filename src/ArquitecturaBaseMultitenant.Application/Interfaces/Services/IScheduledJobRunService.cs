using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Historial global del calendario. Los límites de cada escritura son independientes del trabajo registrado.</summary>
public interface IScheduledJobRunService
{
    Task<Result<long>> StartAsync(string jobId, CancellationToken ct);
    Task<Result> FinishAsync(long number, ScheduledJobResult result, CancellationToken ct);
    Task<Result> SkipAsync(string jobId, CancellationToken ct);
}
