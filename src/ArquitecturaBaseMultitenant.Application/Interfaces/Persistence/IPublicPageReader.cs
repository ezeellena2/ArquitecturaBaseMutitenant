using ArquitecturaBaseMultitenant.Application.Models.PublicSite;
using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Separa lo publicado, que se lee sin sesión, de la página que edita la organización y la que modera Plataforma.</summary>
public interface IPublicPageReader
{
    Task<PublicPageRow?> FindCurrentAsync(CancellationToken cancellationToken);
    Task<PlatformPublicSiteResponse?> FindModerationAsync(string? slug, CancellationToken cancellationToken);
    Task<PublicSitePageRow?> FindPublishedAsync(Guid businessTenantId, string slug, CancellationToken cancellationToken);
    Task<PublicLogoRow?> FindPublishedLogoAsync(Guid businessTenantId, string slug, CancellationToken cancellationToken);
}
