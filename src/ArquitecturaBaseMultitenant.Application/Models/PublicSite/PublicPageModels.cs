using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Models.PublicSite;

/// <summary>El correo y el teléfono llegan como texto; el validador y el servicio los normalizan en Application.</summary>
public sealed record UpdatePublicPageRequest(string? Slug, string? Name, string? Description,
    string? ContactEmail, string? ContactPhoneCountry, string? ContactPhoneNumber, string? Address, string? Website,
    string? LogoBase64, string? LogoContentType, bool RemoveLogo, uint? Version)
{
    public override string ToString() => nameof(UpdatePublicPageRequest);
}

public sealed record SetPublicPagePublicationRequest(uint? Version);

public sealed record PublicPageResponse(string? Slug, string Name, string? Description,
    string? LogoDataUri, Email? ContactEmail, PhoneNumber? ContactPhone, string? Address,
    string? Website, bool IsPublished, DateTime? PublishBlockedAtUtc,
    string? PublishBlockedReason, uint Version);

public sealed record PublicPageRow(string Name, string? Description, byte[]? LogoBytes,
    string? LogoContentType, Email? ContactEmail, PhoneNumber? ContactPhone, string? Address,
    string? Website, bool IsPublished, DateTime? PublishBlockedAtUtc,
    string? PublishBlockedReason, uint Version);
