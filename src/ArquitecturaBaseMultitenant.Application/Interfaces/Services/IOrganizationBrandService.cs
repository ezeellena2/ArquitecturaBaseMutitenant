using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Consulta y guarda la marca de la organización de la sesión, incluidas las restauraciones.</summary>
public interface IOrganizationBrandService
{
    Task<Result<OrganizationBrandResponse>> GetAsync(CancellationToken cancellationToken);

    Task<Result<UpdateOrganizationBrandResponse>> UpdateAsync(UpdateOrganizationBrandRequest request,
        CancellationToken cancellationToken);
}
