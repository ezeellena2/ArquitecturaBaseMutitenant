using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>Almacén temporal exclusivo de organización. Caducidad desde el instante de prueba,
/// según política del servidor. Nunca ampliar al leer. El commit consume la versión probada.</summary>
internal interface IOrganizationOpenRouterConnectionProofStore
{
    TimeSpan Lifetime { get; }
    Task<bool> StoreAsync(OrganizationOpenRouterConnectionProof proof, CancellationToken ct);
    Task<OrganizationOpenRouterConnectionProof?> ReadAsync(Guid id, OrganizationOpenRouterActor actor, CancellationToken ct);
}
