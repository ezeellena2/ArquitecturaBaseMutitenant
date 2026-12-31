using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>Pruebas compartidas entre réplicas de la organización activa. El plazo corre desde la prueba.
/// Leer no consume el comprobante. Guardar la conexión exige reautorizar y avanzar la versión bajo bloqueo.</summary>
public interface IOrganizationOpenRouterProofCache
{
    TimeSpan Lifetime { get; }
    Task<bool> StoreAsync(PendingOrganizationOpenRouterConnection proof, CancellationToken ct);
    Task<PendingOrganizationOpenRouterConnection?> ReadAsync(Guid id, OrganizationOpenRouterProofScope scope, CancellationToken ct);
}
