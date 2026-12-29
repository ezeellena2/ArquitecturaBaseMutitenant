using ArquitecturaBaseMultitenant.Domain.Branding;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Guarda la marca de la organización activa y retiene sus últimas elecciones en la misma transacción.</summary>
public interface IOrganizationBrandRepository
{
    Task<OrganizationBrand?> GetCurrentAsync(uint expectedVersion, CancellationToken cancellationToken);
    void Add(OrganizationBrand brand);
    Task SaveRevisionAsync(OrganizationBrand brand, Guid? userId, Guid? integrationCredentialId,
        DateTime atUtc, CancellationToken cancellationToken);
}
