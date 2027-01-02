using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>
/// Arma el membrete de un correo o un PDF que la organización le manda a alguien, desde cualquier área. El logo y el color no
/// dependen de que la página esté publicada. El contacto sí, y el bloqueo de Plataforma frena todo menos el nombre.
/// </summary>
public sealed class OrganizationLetterheadBuilder(ITenantReader tenants, ITenantContext tenant, IPublicPageReader pages,
    IOrganizationBrandReader brands, BrandImageResolver images)
{
    private const string DarkInk = "#17253A";
    private const double DarkEnough = 0.2;

    /// <summary>El membrete entero, con los bytes del logo.</summary>
    public async Task<OrganizationLetterhead> BuildAsync(CancellationToken cancellationToken)
    {
        var (letterhead, logo, palette) = await DescribeAsync(cancellationToken);
        return logo is null || await images.FindAsync(logo.Key, cancellationToken) is not { } content ? letterhead
            : letterhead with { Logo = new LetterheadLogo(content, logo.Width, logo.Height, logo.Tone == BrandImageTone.Light ? Plate(palette) : null) };
    }

    /// <summary>La cabecera de un correo. No abre el logo, que el canal lee al mandar: sirve adentro de una transacción.</summary>
    public async Task<EmailNoticeHeader> BuildEmailHeaderAsync(CancellationToken cancellationToken)
    {
        var (letterhead, logo, _) = await DescribeAsync(cancellationToken);
        return new EmailNoticeHeader(letterhead.Name, logo is not null, letterhead.Color);
    }

    private async Task<(OrganizationLetterhead Letterhead, BrandImageResponse? Logo, BrandPalette Palette)> DescribeAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequiredTenantId;
        var organization = await tenants.FindByIdAsync(tenantId, cancellationToken)
            ?? throw Invariant.Broken($"The organization {tenantId} of a letterhead does not exist.");
        var page = await pages.FindCurrentAsync(cancellationToken);
        if (organization.Status != TenantStatus.Active || page?.PublishBlockedAtUtc is not null)
            return (new OrganizationLetterhead(organization.Name), null, BrandPalette.Empty);

        var published = page is { IsPublished: true } ? page : null;
        var contact = string.Join(" · ", new[] { published?.Address, published?.ContactEmail?.Value, published?.ContactPhone?.Value, published?.Website }
            .OfType<string>());
        var brand = await brands.FindCurrentAsync(cancellationToken);
        var palette = brand is null ? BrandPalette.Empty : BrandPaletteRule.Derive(OrganizationBrandBuilder.Choices(brand.Colors));
        return (new OrganizationLetterhead(published?.Name ?? organization.Name)
        {
            Contact = contact.Length == 0 ? null : contact,
            Color = palette.Tokens.GetValueOrDefault("--marca")?.Value,
        }, brand?.Logo, palette);
    }

    // El logo claro va sobre el color del menú. Si el menú también es claro, sobre la tinta oscura.
    private static string Plate(BrandPalette palette) =>
        palette.Tokens.GetValueOrDefault("--lateral") is { } menu && BrandPaletteRule.RelativeLuminance(menu) < DarkEnough
            ? menu.Value : DarkInk;
}
