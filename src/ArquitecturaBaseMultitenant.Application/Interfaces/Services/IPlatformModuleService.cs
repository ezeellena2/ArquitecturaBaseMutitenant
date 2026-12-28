using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Catálogo y bandeja de pedidos de Plataforma.</summary>
public interface IPlatformModuleService
{
    Task<Result<IReadOnlyList<PlatformModuleResponse>>> ListAsync(CancellationToken ct);
    Task<Result<VersionResponse>> UpdateAsync(string key, UpdateModuleOfferRequest request, CancellationToken ct);
    Task<Result<PagedResult<PlatformModuleRequestResponse>>> ListRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct);
    Task<Result<ModuleRequestFilterCounts>> CountRequestsAsync(ListModuleRequestsRequest request, CancellationToken ct);
    Task<Result<VersionResponse>> ApproveAsync(Guid id, ApproveModuleRequest request, CancellationToken ct);
    Task<Result<VersionResponse>> RejectAsync(Guid id, RejectModuleRequest request, CancellationToken ct);
}
