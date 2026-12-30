using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lectura de la credencial vigente y serialización del primer guardado y la renovación.</summary>
public interface IJiraConnectionRepository
{
    Task<PlatformJiraConnection?> FindAsync(CancellationToken ct);
    Task<string?> FindSiteAsync(CancellationToken ct);
    Task<PlatformJiraConnection?> GetForUpdateAsync(uint expectedVersion, CancellationToken ct);
    void Add(PlatformJiraConnection row);
}
