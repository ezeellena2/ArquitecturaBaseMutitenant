using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.PublicSite;
using ArquitecturaBaseMultitenant.Application.Services.Branding;

namespace ArquitecturaBaseMultitenant.Application.Services.PublicSite;

/// <summary>
/// Lee la marca de una página que ya se comprobó publicada, activa y sin bloquear. Es el único punto sin sesión que entra a
/// la organización para abrir su logo y su ícono.
/// </summary>
internal sealed class PublicBrandResolver(ITenantScope tenantScope, IOrganizationBrandReader brands, BrandImageResolver images)
{
    internal async Task<OrganizationBrandSummaryRow?> FindBrandAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        using var scope = tenantScope.Enter(tenantId);
        return await brands.FindCurrentAsync(cancellationToken);
    }

    internal async Task<PublicSiteLogoResponse?> OpenIconAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        using var scope = tenantScope.Enter(tenantId);
        return (await brands.FindCurrentAsync(cancellationToken))?.Icon is { } icon
            ? await OpenAsync(icon.Key, cancellationToken) : null;
    }

    internal async Task<PublicSiteLogoResponse?> OpenLogoAsync(PublicLogoRow? logo, CancellationToken cancellationToken)
    {
        if (logo?.ImageId is not { } key)
            return logo is { LegacyBytes: { } bytes, LegacyContentType: { } type }
                ? new PublicSiteLogoResponse(bytes, type, logo.Tag) : null;
        using var scope = tenantScope.Enter(logo.BusinessTenantId);
        return await OpenAsync(key, cancellationToken);
    }

    private async Task<PublicSiteLogoResponse?> OpenAsync(Guid key, CancellationToken cancellationToken) =>
        await images.FindAsync(key, cancellationToken) is { } image
            ? new PublicSiteLogoResponse(image.Bytes, image.MediaType, PublicLogoRow.TagOf(key)) : null;
}
