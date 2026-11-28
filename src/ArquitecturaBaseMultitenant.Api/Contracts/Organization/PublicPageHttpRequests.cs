using ArquitecturaBaseMultitenant.Api.Contracts.Common;
using ArquitecturaBaseMultitenant.Application.Models.PublicSite;
using PublicPageModelResponse = ArquitecturaBaseMultitenant.Application.Models.PublicSite.PublicPageResponse;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Organization;

public sealed record UpdatePublicPageHttpRequest(string? Slug, string? Name, string? Description,
    string? ContactEmail, PhoneInputHttpRequest? ContactPhone, string? Address, string? Website,
    string? LogoBase64, string? LogoContentType, bool RemoveLogo, uint? Version)
{
    public override string ToString() => nameof(UpdatePublicPageHttpRequest);
}

public sealed record SetPublicPagePublicationHttpRequest(uint? Version)
{
    public override string ToString() => nameof(SetPublicPagePublicationHttpRequest);
}

public sealed record PublicPageHttpResponse(string? Slug, string Name, string? Description,
    string? LogoDataUri, string? ContactEmail, string? ContactPhone, string? Address,
    string? Website, bool IsPublished, DateTime? PublishBlockedAtUtc,
    string? PublishBlockedReason, uint Version);

public static class PublicPageHttpMappings
{
    public static UpdatePublicPageRequest ToModel(this UpdatePublicPageHttpRequest request) =>
        new(request.Slug, request.Name, request.Description, request.ContactEmail,
            request.ContactPhone?.Country, request.ContactPhone?.Number, request.Address, request.Website,
            request.LogoBase64, request.LogoContentType, request.RemoveLogo, request.Version);

    public static SetPublicPagePublicationRequest ToModel(this SetPublicPagePublicationHttpRequest request) =>
        new(request.Version);

    public static PublicPageHttpResponse ToHttpResponse(this PublicPageModelResponse response) => new(response.Slug,
        response.Name, response.Description, response.LogoDataUri, response.ContactEmail?.DisplayValue,
        response.ContactPhone?.Value, response.Address, response.Website, response.IsPublished,
        response.PublishBlockedAtUtc, response.PublishBlockedReason, response.Version);
}
