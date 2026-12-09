using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Api.Notifications;

internal enum LiveNoticeAuthorization
{
    Closed,
    Denied,
    Allowed,
}

/// <summary>Lee las generaciones y permisos vigentes antes de entregar cada aviso o latido de la conexión.</summary>
internal sealed class LiveNoticeStreamAuthorizer(IServiceScopeFactory scopes, TimeProvider clock)
{
    internal async Task<LiveNoticeAuthorization> CheckAsync(LiveNoticeViewer viewer,
        LiveNoticeDelivery? delivery, CancellationToken ct)
    {
        if (clock.GetUtcNow() >= viewer.ExpiresAtUtc)
        {
            return LiveNoticeAuthorization.Closed;
        }

        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        // Un stream dura más que las generaciones agrupadas que compartió durante la apertura.
        services.GetRequiredService<IRequestCacheGenerations>().RefreshOnNextRead();
        var status = services.GetRequiredService<IAccessStatusCache>();
        if (await status.GetUserStatusAsync(viewer.UserId, ct) != UserStatus.Active)
        {
            return LiveNoticeAuthorization.Closed;
        }

        if (viewer.Access == Access.Platform)
        {
            if (viewer.PlatformSessionId is not { } sessionId
                || (await services.GetRequiredService<IPlatformSessionService>()
                    .CheckSessionAsync(viewer.UserId, sessionId, ct)).IsFailure)
            {
                return LiveNoticeAuthorization.Closed;
            }
        }
        else
        {
            var tenantKind = viewer.Access == Access.Business ? TenantKind.Business : TenantKind.Personal;
            if (viewer.TokenId is not { } tokenId || viewer.TenantId is not { } tenantId
                || !await services.GetRequiredService<ILiveNoticeTokenReader>().IsValidAsync(tokenId, ct)
                || await services.GetRequiredService<ITenantStatusCache>().GetStatusAsync(tenantId, ct) != TenantStatus.Active
                || await status.GetMemberStatusAsync(viewer.UserId, tenantId, tenantKind, ct) != MemberStatus.Active)
            {
                return LiveNoticeAuthorization.Closed;
            }

            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, tenantKind);
        }

        return delivery is null || await CanReadAsync(viewer, delivery, services, ct)
            ? LiveNoticeAuthorization.Allowed
            : LiveNoticeAuthorization.Denied;
    }

    private static async Task<bool> CanReadAsync(LiveNoticeViewer viewer, LiveNoticeDelivery delivery,
        IServiceProvider services, CancellationToken ct)
    {
        var notice = delivery.Notice;
        var personal = delivery.Address == LiveNoticeAddress.User(viewer.UserId);
        if (notice.Kind == LiveNoticeKind.Account)
        {
            return personal && notice.CompanyId is null;
        }

        if (notice.Kind == LiveNoticeKind.WhatsAppPersonal)
        {
            return personal && viewer.Access == Access.Consumer && notice.CompanyId is null;
        }

        if (notice.Kind == LiveNoticeKind.Assistant && personal && notice.CompanyId is null)
        {
            var guard = services.GetServices<ILiveNoticeTopicGuard>().SingleOrDefault(guard => guard.Topic == notice.Kind);
            return guard is not null && await guard.IsVisibleAsync(viewer.UserId, viewer.Access, viewer.TenantId, notice, ct);
        }

        if (viewer.Access == Access.Platform && delivery.Address == LiveNoticeAddress.Platform && notice.CompanyId is null)
        {
            var permission = notice.Kind switch
            {
                LiveNoticeKind.PlatformOrganization => PlatformPermissions.Tenants.Read,
                LiveNoticeKind.PlatformRecovery => PlatformPermissions.Recoveries.Manage,
                LiveNoticeKind.WhatsAppPlatform => PlatformPermissions.WhatsApp.Attend,
                _ => null,
            };
            return permission is not null && await services.GetRequiredService<IPlatformPermissionService>()
                .HasPermissionAsync(viewer.UserId, permission, ct);
        }

        if (viewer.Access != Access.Business || viewer.TenantId is not { } tenantId
            || delivery.Address != LiveNoticeAddress.Tenant(tenantId))
        {
            return false;
        }

        var requirement = notice.Kind switch
        {
            LiveNoticeKind.WhatsAppCustomers => (Feature: "whatsapp", Permission: Permissions.WhatsApp.Customers),
            LiveNoticeKind.WhatsAppInternal => (Feature: "whatsapp", Permission: Permissions.WhatsApp.Internal),
            LiveNoticeKind.Forms => (Feature: "forms", Permission: Permissions.Forms.Read),
            LiveNoticeKind.FormPublicationNotification => (Feature: "forms", Permission: Permissions.Forms.Publish),
            _ => default,
        };
        if (requirement.Permission is null || !await services.GetRequiredService<IFeatureService>()
                .IsEnabledAsync(requirement.Feature!, ct))
        {
            return false;
        }

        var permissions = services.GetRequiredService<IPermissionService>();
        return notice.CompanyId is { } companyId
            ? await permissions.HasCompanyPermissionAsync(viewer.UserId, companyId, requirement.Permission, ct)
            : await permissions.HasPermissionAsync(viewer.UserId, requirement.Permission, ct);
    }
}
