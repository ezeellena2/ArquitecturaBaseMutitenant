using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Application.Models.Common;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Catálogo de módulos de Plataforma.</summary>
public interface IPlatformModuleService
{
    Task<Result<IReadOnlyList<PlatformModuleResponse>>> ListAsync(CancellationToken ct);
    Task<Result<VersionResponse>> UpdateAsync(string key, UpdateModuleOfferRequest request, CancellationToken ct);
}
