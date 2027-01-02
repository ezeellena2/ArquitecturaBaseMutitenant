using ArquitecturaBaseMultitenant.Application.Models.PublicSite;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Lo que ve un visitante en el subdominio de una organización publicada.</summary>
public interface IPublicSiteService
{
    Task<Result<PublicSiteResponse>> GetAsync(CancellationToken cancellationToken);
    Task<Result<PublicSiteLogoResponse>> GetLogoAsync(CancellationToken cancellationToken);

    Task<Result<PublicSiteLogoResponse>> GetIconAsync(CancellationToken cancellationToken);
}
