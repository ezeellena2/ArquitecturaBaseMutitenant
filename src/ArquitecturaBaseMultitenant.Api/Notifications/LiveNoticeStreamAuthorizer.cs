using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Api.Notifications;

/// <summary>Qué hacer con un aviso: cerrar la conexión, saltearlo o entregarlo.</summary>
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

            // E10-H: la organización dejó de estar disponible o la sesión quedó vieja. La próxima conexión recibe el motivo.
            if (viewer.Access == Access.Business && (await services.GetRequiredService<ITenantAvailability>().GetAsync(tenantId, ct))
                .RejectionFor(viewer.TenantRevision) is not null)
            {
                return LiveNoticeAuthorization.Closed;
            }

            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, tenantKind);
        }

        return delivery is null || await services.GetRequiredService<ILiveNoticeService>()
                .CanReadAsync(viewer.UserId, viewer.Access, viewer.TenantId, delivery, ct)
            ? LiveNoticeAuthorization.Allowed
            : LiveNoticeAuthorization.Denied;
    }
}
