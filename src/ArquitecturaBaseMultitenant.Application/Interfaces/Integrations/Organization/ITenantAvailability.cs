using ArquitecturaBaseMultitenant.Application.Models.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;

/// <summary>
/// Dice si se puede trabajar ahora con los datos de una organización (E10-H, K1). Se pregunta después de autorizar, y la
/// respuesta sale de la base central: tiene que poder contestar aunque no responda la base de esa organización.
/// </summary>
public interface ITenantAvailability
{
    Task<TenantAvailability> GetAsync(Guid tenantId, CancellationToken cancellationToken);
}
