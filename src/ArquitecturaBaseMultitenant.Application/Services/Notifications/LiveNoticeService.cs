using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Notifications;

/// <summary>Comprueba el destinatario y su permiso vigente antes de entregar una señal en vivo.</summary>
internal sealed class LiveNoticeService(ILiveNoticeFeed feed, IEnumerable<ILiveNoticeTopicGuard> topicGuards,
    IPlatformPermissionService platformPermissions, TimeProvider clock, ILogger<LiveNoticeService> logger) : ILiveNoticeService
{
    public Task<ILiveNoticeSubscription> SubscribeAsync(IReadOnlyList<LiveNoticeAddress> addresses) =>
        OperationLog.RunQuietValueAsync(logger, clock, "SubscribeLiveNotices", () => Task.FromResult(feed.Subscribe(addresses)));

    public Task<bool> CanReadAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery, CancellationToken cancellationToken) =>
        OperationLog.RunQuietValueAsync(logger, clock, "CanReadLiveNotice", () => CanReadCoreAsync(userId, access, tenantId, delivery, cancellationToken));

    private async Task<bool> CanReadCoreAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery, CancellationToken ct)
    {
        var notice = delivery.Notice;
        var address = delivery.Address;
        var matched = address.Audience switch
        {
            LiveNoticeAudience.User => address.Id == userId && notice.CompanyId is null,
            LiveNoticeAudience.Tenant => access == Access.Business && address.Id == tenantId,
            LiveNoticeAudience.Platform => access == Access.Platform && address == LiveNoticeAddress.Platform && notice.CompanyId is null,
            _ => false,
        };
        if (!matched)
        {
            return false;
        }

        if (notice.Kind == LiveNoticeKind.Account)
        {
            return address.Audience == LiveNoticeAudience.User;
        }

        if (notice.Kind is LiveNoticeKind.PlatformOrganization or LiveNoticeKind.PlatformRecovery or LiveNoticeKind.PlatformModuleRequest)
        {
            var permission = notice.Kind switch
            {
                LiveNoticeKind.PlatformOrganization => PlatformPermissions.Tenants.Read,
                LiveNoticeKind.PlatformModuleRequest => PlatformPermissions.Modules.Manage,
                _ => PlatformPermissions.Recoveries.Manage,
            };
            return address.Audience == LiveNoticeAudience.Platform
                && await platformPermissions.HasPermissionAsync(userId, permission, ct);
        }

        var guard = topicGuards.SingleOrDefault(guard => guard.Handles(notice.Kind));
        return guard is not null && await guard.IsVisibleAsync(userId, access, tenantId, delivery, ct);
    }
}
