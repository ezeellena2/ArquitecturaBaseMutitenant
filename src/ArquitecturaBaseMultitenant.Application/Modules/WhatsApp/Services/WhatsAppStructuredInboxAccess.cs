using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppStructuredInboxAccess(ICurrentUser user, IFeatureService features,
    IPermissionService permissions, ITenantContext tenant, WhatsAppAttendancePolicy attendance)
    : IStructuredInboxAccess
{
    public async Task<bool> CanAttendAsync(StructuredConversationInbox inbox, CancellationToken ct)
    {
        if (!await features.IsEnabledAsync(WhatsAppFeature.Key, ct)) return false;
        if (Target(inbox) is not { } found) return false;
        if (user.IntegrationCredentialId is { } credentialId)
        {
            var granted = await permissions.GetIntegrationPermissionsAsync(credentialId, ct);
            return granted.TenantId == tenant.RequiredTenantId
                && granted.Assigned.Contains(WhatsAppMemberAccessObserver.AttendPermission(found), StringComparer.Ordinal);
        }

        return user.UserId is { } userId && await attendance.CanAttendAsync(userId, found, ct);
    }

    public async Task<bool> CanAttendAsync(Guid authorizedAccountId, StructuredConversationInbox inbox, CancellationToken ct) =>
        user.IntegrationCredentialId is null && (user.UserId is null || user.UserId == authorizedAccountId)
        && Target(inbox) is { } target && await features.IsEnabledAsync(WhatsAppFeature.Key, ct)
        && await attendance.CanAttendAsync(authorizedAccountId, target, ct);

    private static WhatsAppInbox? Target(StructuredConversationInbox inbox) => inbox switch
    {
        StructuredConversationInbox.Customers => WhatsAppInbox.Customers,
        StructuredConversationInbox.Internal => WhatsAppInbox.Internal,
        _ => null,
    };
}
