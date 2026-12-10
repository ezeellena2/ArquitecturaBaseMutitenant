using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormSettingsService
{
    Task<Result<FormOrganizationSettingsResponse>> GetOrganizationAsync(CancellationToken ct);
    Task<Result<FormPlatformSettingsResponse>> GetPlatformAsync(CancellationToken ct);
    Task<Result<VersionResponse>> UpdateOrganizationAsync(UpdateFormSettingsRequest request, CancellationToken ct);
    Task<Result<VersionResponse>> UpdatePlatformAsync(UpdateFormSettingsRequest request, CancellationToken ct);
}
