using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Consulta paginada y filtros de la bandeja de módulos instalados.</summary>
public interface IPlatformModuleRequestService
{
    Task<Result<PagedResult<PlatformModuleRequestResponse>>> ListRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct);
    Task<Result<ModuleRequestFilterCounts>> CountRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct);
}
