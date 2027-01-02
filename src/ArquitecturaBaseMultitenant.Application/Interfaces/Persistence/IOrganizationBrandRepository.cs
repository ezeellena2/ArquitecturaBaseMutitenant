using ArquitecturaBaseMultitenant.Domain.Branding;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Guarda la marca de la organización activa y retiene sus últimas elecciones en la misma transacción.</summary>
public interface IOrganizationBrandRepository
{
    Task<OrganizationBrand?> GetCurrentAsync(uint expectedVersion, CancellationToken cancellationToken);
    void Add(OrganizationBrand brand);
    Task SaveRevisionAsync(OrganizationBrand brand, Guid? userId, Guid? integrationCredentialId,
        DateTime atUtc, CancellationToken cancellationToken);

    /// <summary>Toma el turno de las imágenes de la organización y devuelve el logo puesto: la página nueva lo copia.</summary>
    Task<Guid?> LockLogoAsync(CancellationToken cancellationToken);

    Task<OrganizationBrandImage?> GetImageAsync(BrandImageKind kind, CancellationToken cancellationToken);
    void Add(OrganizationBrandImage image);
}
