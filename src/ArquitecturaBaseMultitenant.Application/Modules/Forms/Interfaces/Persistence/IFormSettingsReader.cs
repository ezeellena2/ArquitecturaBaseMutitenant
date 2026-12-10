namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public sealed record FormPlatformSettingsRow(int MaxFileMiB, uint Version);
public sealed record FormOrganizationSettingsRow(int MaxFileMiB, uint Version);

public interface IFormSettingsReader
{
    Task<FormPlatformSettingsRow?> FindPlatformAsync(CancellationToken ct);
    Task<FormOrganizationSettingsRow?> FindOrganizationAsync(CancellationToken ct);
}
