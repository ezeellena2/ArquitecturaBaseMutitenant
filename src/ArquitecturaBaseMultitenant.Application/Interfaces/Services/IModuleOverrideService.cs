using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Los topes de una organización y sus excepciones, desde Plataforma y con la versión que vio el operador.</summary>
public interface IModuleOverrideService
{
    Task<Result<IReadOnlyList<PlatformLimitResponse>>> ListAsync(Guid tenantId, CancellationToken ct);
    Task<Result<VersionResponse>> SetAsync(Guid tenantId, string key, SetModuleLimitRequest request, CancellationToken ct);
    Task<Result> RemoveAsync(Guid tenantId, string key, uint? version, string? reason, CancellationToken ct);
}
