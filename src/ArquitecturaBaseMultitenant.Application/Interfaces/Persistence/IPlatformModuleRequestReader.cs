using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lectura global restringida a las claves instaladas que admite el catálogo de Plataforma.</summary>
public interface IPlatformModuleRequestReader
{
    Task<PagedResult<PlatformModuleRequestRow>> ListAsync(ListModuleRequestsRequest request, string[] keys, CancellationToken ct);
    Task<ModuleRequestFilterCounts> CountAsync(ListModuleRequestsRequest request, string[] keys, CancellationToken ct);
    Task<ModuleRequestTargetRow?> FindTargetAsync(Guid id, string[] keys, CancellationToken ct);
}
