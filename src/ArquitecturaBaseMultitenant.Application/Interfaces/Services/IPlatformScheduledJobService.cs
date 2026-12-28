using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Horarios instalados, su última ejecución y el historial visible para el operador de Plataforma.</summary>
public interface IPlatformScheduledJobService
{
    Task<Result<ScheduledJobsResponse>> ListAsync(CancellationToken ct);
    Task<Result<ScheduledJobDetailResponse>> FindAsync(string id, CancellationToken ct);
    Task<Result<CursorResult<ScheduledJobRunResponse>>> RunsAsync(ListScheduledJobRunsRequest request, CancellationToken ct);
}
