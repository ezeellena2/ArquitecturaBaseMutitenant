using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Excepciones autorizadas desde Plataforma, con la revisión que vio el operador.</summary>
internal interface IModuleOverrideService
{
    Task<Result<VersionResponse>> SetAsync(Guid tenantId, string key, ModuleLimitValue value, DateOnly? expiresOn, uint version,
        string reason, CancellationToken ct);
    Task<Result> RemoveAsync(Guid tenantId, string key, uint version, string reason, CancellationToken ct);
}
