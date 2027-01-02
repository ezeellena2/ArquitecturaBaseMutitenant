using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Consultar qué tiene trabado una organización, con un motivo que queda registrado antes de leer.</summary>
public interface IPlatformWorkCaseService
{
    Task<Result<WorkScopeResponse>> OpenAsync(OpenWorkScopeRequest request, CancellationToken ct);
    Task<Result<CursorResult<WorkCaseResponse>>> ListAsync(string? scope, ListWorkCasesRequest request, CancellationToken ct);
    Task<Result<WorkCaseDetailResponse>> FindAsync(string? scope, string caseRef, string? cursor, CancellationToken ct);
}
