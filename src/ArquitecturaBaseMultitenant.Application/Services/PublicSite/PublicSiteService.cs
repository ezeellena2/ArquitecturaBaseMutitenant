using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.PublicSite;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.PublicSite;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.PublicSite;

/// <summary>Entrega la página publicada del subdominio con la marca de su organización. Lo que no está publicado responde siempre lo mismo.</summary>
internal sealed class PublicSiteService(IPublicPageReader pages, IPublicSiteContext publicSite, PublicBrandResolver brands,
    TimeProvider timeProvider, ILogger<PublicSiteService> logger) : IPublicSiteService
{
    public Task<Result<PublicSiteResponse>> GetAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PublicSiteResponse>(logger, timeProvider, "GetPublicSite", async () =>
        {
            if (publicSite.BusinessTenantId is not { } tenantId || publicSite.Slug is not { } slug)
                return PublicPageErrors.NotFound;

            var page = await pages.FindPublishedAsync(tenantId, slug, cancellationToken);
            if (page is null) return PublicPageErrors.NotFound;

            var logoUrl = page.LogoTag is { } tag ? "/api/public-site/logo?v=" + tag : null;
            var brand = await brands.FindBrandAsync(tenantId, cancellationToken);
            return new PublicSiteResponse(slug, page.Name, page.Description, logoUrl,
                page.Address, page.Phone, page.Email, page.Website)
            {
                Brand = brand is null ? null : new PublicSiteBrandResponse(brand.Colors, brand.Font,
                    brand.Icon is { } icon ? "/api/public-site/icon?v=" + PublicLogoRow.TagOf(icon.Key) : null,
                    brand.Logo?.Tone ?? BrandImageTone.Neutral),
            };
        });

    public Task<Result<PublicSiteLogoResponse>> GetLogoAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PublicSiteLogoResponse>(logger, timeProvider, "GetPublicSiteLogo", async () =>
        {
            if (publicSite.BusinessTenantId is not { } tenantId || publicSite.Slug is not { } slug)
                return PublicPageErrors.NotFound;

            var logo = await brands.OpenLogoAsync(await pages.FindPublishedLogoAsync(tenantId, slug, cancellationToken), cancellationToken);
            return logo is null ? PublicPageErrors.NotFound : logo;
        });

    public Task<Result<PublicSiteLogoResponse>> GetIconAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<PublicSiteLogoResponse>(logger, timeProvider, "GetPublicSiteIcon", async () =>
        {
            if (publicSite.BusinessTenantId is not { } tenantId || publicSite.Slug is not { } slug
                || await pages.FindPublishedAsync(tenantId, slug, cancellationToken) is null)
                return PublicPageErrors.NotFound;

            var icon = await brands.OpenIconAsync(tenantId, cancellationToken);
            return icon is null ? BrandErrors.ImageNotFound : icon;
        });
}
