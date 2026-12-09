using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppLiveNoticeGuard(IFeatureService features, IPermissionService permissions,
    IPlatformPermissionService platformPermissions) : ILiveNoticeTopicGuard
{
    public bool Handles(LiveNoticeKind topic) => topic is LiveNoticeKind.WhatsAppCustomers or LiveNoticeKind.WhatsAppInternal
        or LiveNoticeKind.WhatsAppPlatform or LiveNoticeKind.WhatsAppPersonal;

    public async Task<bool> IsVisibleAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery, CancellationToken ct)
    {
        var notice = delivery.Notice;
        var audience = delivery.Address.Audience;
        if (notice.Kind == LiveNoticeKind.WhatsAppPersonal)
        {
            return audience == LiveNoticeAudience.User && access == Access.Consumer;
        }

        if (notice.Kind == LiveNoticeKind.WhatsAppPlatform)
        {
            return audience == LiveNoticeAudience.Platform
                && await platformPermissions.HasPermissionAsync(userId, PlatformPermissions.WhatsApp.Attend, ct);
        }

        if (audience != LiveNoticeAudience.Tenant || !await features.IsEnabledAsync(WhatsAppFeature.Key, ct))
        {
            return false;
        }

        var permission = notice.Kind == LiveNoticeKind.WhatsAppCustomers ? Permissions.WhatsApp.Customers : Permissions.WhatsApp.Internal;
        return notice.CompanyId is { } companyId
            ? await permissions.HasCompanyPermissionAsync(userId, companyId, permission, ct)
            : await permissions.HasPermissionAsync(userId, permission, ct);
    }
}
