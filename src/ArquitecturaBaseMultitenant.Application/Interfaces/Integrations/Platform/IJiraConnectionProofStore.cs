using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>Prueba cifrada de corta duración. La configuración vigente nunca depende de este almacén.</summary>
public interface IJiraConnectionProofStore
{
    Task<bool> StoreAsync(PendingJiraConnection candidate, CancellationToken ct);
    Task<PendingJiraConnection?> ReadAsync(Guid id, Guid userId, Guid sessionId, CancellationToken ct);
}
