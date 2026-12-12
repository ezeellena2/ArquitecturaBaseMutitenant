using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormEmailBrandingBuilder(ITenantReader tenants, ITenantContext tenant, IPublicPageReader pages, IPublicOrigin origin)
{
    internal async Task<EmailNoticeHeader> BuildAsync(CancellationToken ct)
    {
        var organization = await tenants.FindByIdAsync(tenant.RequiredTenantId, ct)
            ?? throw new InvalidOperationException("The form email requires an organization.");
        var page = await pages.FindCurrentAsync(ct);
        if (page is not { IsPublished: true, PublishBlockedAtUtc: null })
            return new EmailNoticeHeader(organization.Name, null);

        var logo = page.LogoBytes is { Length: > 0 } && organization.Slug is { } slug && origin.Value is not null
            ? origin.Absolute($"/api/directory/{Uri.EscapeDataString(slug)}/logo?v={VersionWireFormatter.Format(page.Version)}")
            : null;
        return new EmailNoticeHeader(page.Name, logo);
    }
}
