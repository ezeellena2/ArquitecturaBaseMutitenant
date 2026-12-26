using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormsLiveNoticeGuard(IFeatureService features, IPermissionService permissions) : ILiveNoticeTopicGuard
{
    public bool Handles(LiveNoticeKind topic) => topic is LiveNoticeKind.Forms or LiveNoticeKind.FormPublicationNotification
        or LiveNoticeKind.FormWorkflowNotification or LiveNoticeKind.FormDocumentChanged;

    public async Task<bool> IsVisibleAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery, CancellationToken ct)
    {
        if (delivery.Address.Audience != LiveNoticeAudience.Tenant || delivery.Notice.CompanyId is not null
            || !await features.IsEnabledAsync("forms", ct))
        {
            return false;
        }

        if (delivery.Notice.Kind == LiveNoticeKind.FormDocumentChanged)
            return access == Access.Business && delivery.Address.Id == tenantId && delivery.Notice.Id == tenantId
                && await permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsRead, ct);
        if (delivery.Notice.Kind == LiveNoticeKind.FormWorkflowNotification)
            return await permissions.HasPermissionAsync(userId, Permissions.Forms.ApprovalsDecide, ct)
                || await permissions.HasPermissionAsync(userId, Permissions.Forms.RulesManage, ct);
        if (delivery.Notice.Kind == LiveNoticeKind.Forms)
        {
            return await permissions.HasPermissionAsync(userId, Permissions.Forms.Read, ct)
                || await permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsRead, ct)
                || await permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsCreate, ct)
                || await permissions.HasPermissionAsync(userId, Permissions.Forms.ApprovalsDecide, ct);
        }

        return await permissions.HasPermissionAsync(userId, Permissions.Forms.Publish, ct);
    }
}
