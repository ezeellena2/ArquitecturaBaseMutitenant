using ArquitecturaBaseMultitenant.Application.Models.Branding;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Separa el resumen sin nombres de la sesión del historial que exige permiso de lectura.</summary>
public interface IOrganizationBrandReader
{
    Task<OrganizationBrandSummaryRow?> FindCurrentAsync(CancellationToken cancellationToken);
    Task<OrganizationBrandRow?> FindDetailAsync(CancellationToken cancellationToken);
}
