using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>Almacén temporal compartido de pruebas protegidas. Perder una prueba obliga a repetirla.</summary>
public interface IOpenRouterConnectionProofStore
{
    Task<bool> StoreAsync(PendingOpenRouterConnection proof, CancellationToken ct);
    Task<PendingOpenRouterConnection?> ReadAsync(Guid testId, Guid operatorId, Guid sessionId, CancellationToken ct);
}
