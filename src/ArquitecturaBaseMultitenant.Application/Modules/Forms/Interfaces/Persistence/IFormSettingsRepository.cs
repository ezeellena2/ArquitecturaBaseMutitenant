using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormSettingsRepository
{
    Task<FormPlatformSettings?> GetPlatformForUpdateAsync(uint expectedVersion, CancellationToken ct);
    Task<FormOrganizationSettings?> GetOrganizationForUpdateAsync(uint expectedVersion, CancellationToken ct);
    void Add(FormPlatformSettings settings);
    void Add(FormOrganizationSettings settings);
    void MarkUpdated(FormPlatformSettings settings);
    void MarkUpdated(FormOrganizationSettings settings);
}
