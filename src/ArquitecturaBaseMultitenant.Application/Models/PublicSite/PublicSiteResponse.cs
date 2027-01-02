using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.PublicSite;

/// <summary>Contenido publicado del sitio; no expone identificadores ni estado de administración.</summary>
public sealed record PublicSiteResponse(string Slug, string Name, string? Description,
    string? LogoUrl, string? Address, PhoneNumber? Phone, Email? Email, string? Website)
{
    public PublicSiteBrandResponse? Brand { get; init; }
}

/// <summary>Los colores, la letra y el ícono con los que se pinta el sitio. Son los de su dirección y no los de quien mira.</summary>
public sealed record PublicSiteBrandResponse(OrganizationBrandColorsResponse Colors, string Font, string? IconUrl, BrandImageTone LogoTone);

/// <summary>Proyección de lectura pública. La etiqueta cambia con el logo y es null si no hay uno.</summary>
public sealed record PublicSitePageRow(string Name, string? Description, string? Address,
    PhoneNumber? Phone, Email? Email, string? Website, string? LogoTag);

/// <summary>Imagen para la respuesta binaria HTTP; nunca se serializa como contenido de la página.</summary>
public sealed record PublicSiteLogoResponse(byte[] Bytes, string ContentType, string Tag);

/// <summary>El logo de una página publicada: la imagen de Marca o, si nadie la tocó, los bytes que ya tenía la página.</summary>
public sealed record PublicLogoRow(Guid BusinessTenantId, Guid? ImageId, byte[]? LegacyBytes, string? LegacyContentType, uint Version)
{
    public string Tag => TagOf(ImageId, hasLegacy: true, Version)!;

    public static string TagOf(Guid imageId) => imageId.ToString("N", CultureInfo.InvariantCulture);

    public static string? TagOf(Guid? imageId, bool hasLegacy, uint version) => imageId is { } id ? TagOf(id)
        : hasLegacy ? VersionWireFormatter.Format(version) : null;
}
