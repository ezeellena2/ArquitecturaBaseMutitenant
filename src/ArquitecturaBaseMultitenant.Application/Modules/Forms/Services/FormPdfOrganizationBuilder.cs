using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormPdfOrganizationBuilder(IPublicPageReader pages, ITenantSettingsReader settings)
{
    public async Task<FormPdfOrganization> BuildAsync(CancellationToken ct)
    {
        if (await pages.FindCurrentAsync(ct) is { IsPublished: true, PublishBlockedAtUtc: null } page)
        {
            var contact = string.Join(" · ", new[] { page.Address, page.ContactEmail?.Value, page.ContactPhone?.Value, page.Website }
                .OfType<string>());
            var logoType = page.LogoContentType is FileMediaTypes.Png or FileMediaTypes.Jpeg or FileMediaTypes.Webp
                ? page.LogoContentType : null;
            return new FormPdfOrganization(page.Name, logoType is null ? null : page.LogoBytes, logoType,
                contact.Length == 0 ? null : contact);
        }

        var organization = await settings.FindCurrentAsync(ct)
            ?? throw new InvalidOperationException("A form requires an organization.");
        return new FormPdfOrganization(organization.TenantName, null, null, null);
    }

    public static FormPdfOrganizationResponse ToResponse(FormPdfOrganization organization) => new(organization.Name,
        organization is { Logo: { Length: > 0 } logo, LogoType: { } type }
            ? $"data:{type};base64,{Convert.ToBase64String(logo)}" : null, organization.Contact);
}
