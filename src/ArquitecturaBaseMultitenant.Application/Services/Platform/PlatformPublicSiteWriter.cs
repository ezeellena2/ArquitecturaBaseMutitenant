using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.PublicSite;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Aplica el bloqueo o la habilitación de la página y deja su auditoría y su aviso en la misma transacción.</summary>
internal sealed class PlatformPublicSiteWriter(IPublicPageRepository pages, IOrganizationBrandRepository brands, ITenantRepository tenants,
    PlatformAuditWriter audit, IAuditLog auditLog, PlatformTenantNotifier notices, TimeProvider clock)
{
    internal async Task<Result<PublicPage>> ChangeAsync(Guid tenantId, Guid operatorId, PlatformTenantStateRequest request,
        bool blocked, CancellationToken ct)
    {
        var tenant = await tenants.GetByIdAsync(tenantId, ct);
        if (tenant is not { Kind: TenantKind.Business }) return TenantErrors.NotFound;
        var page = await pages.GetCurrentAsync(request.Version!.Value, ct);
        var isNew = page is null;
        if (page is null)
        {
            // Bloquear frena también el logo de los correos y los PDF, así que vale aunque todavía no haya página.
            if (!blocked || request.Version.Value != 0) return PublicPageErrors.NotFound;
            page = PublicPage.Create();
            page.AdoptLogo(await brands.LockLogoAsync(ct));
            var named = page.UpdateContent(tenant.Name, null, null, null, null, null);
            if (named.IsFailure) return named.Error;
        }

        var wasPublished = page.IsPublished;
        var wasBlocked = page.PublishBlockedAtUtc is not null;
        var changed = blocked
            ? page.ApplyModerationBlock(request.Reason, operatorId, clock.GetUtcNow().UtcDateTime)
            : page.AllowPublish();
        if (changed.IsFailure) return changed.Error;
        if (isNew) pages.Add(page);
        else pages.MarkUpdated(page);
        var changes = new SecurityEventChanges();
        changes.AddBoolean("publicPage.isPublished", wasPublished, page.IsPublished);
        changes.AddBoolean("publicPage.publishBlocked", wasBlocked, page.PublishBlockedAtUtc is not null);
        audit.Record(tenantId, blocked ? SecurityEventType.PublicPageUnpublished : SecurityEventType.PublicPagePublicationAllowed,
            request.Reason!, changes);
        auditLog.Record(isNew ? AuditAction.Created : AuditAction.Updated, nameof(PublicPage), page.Id,
            new Dictionary<string, object?> { ["isPublished"] = page.IsPublished, ["publishBlocked"] = blocked });
        await notices.EnqueuePageModerationAsync(tenant, blocked, ct);
        return page;
    }
}
