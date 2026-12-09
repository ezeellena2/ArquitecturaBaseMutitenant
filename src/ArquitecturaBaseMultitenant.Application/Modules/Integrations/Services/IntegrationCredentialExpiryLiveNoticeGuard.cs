using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal sealed class IntegrationCredentialExpiryLiveNoticeGuard(IFeatureService features, IPermissionService permissions)
    : ILiveNoticeTopicGuard
{
    public bool Handles(LiveNoticeKind topic) => topic == LiveNoticeKind.IntegrationCredentialExpiry;

    public async Task<bool> IsVisibleAsync(Guid userId, Access access, Guid? tenantId, LiveNoticeDelivery delivery,
        CancellationToken cancellationToken) =>
        access == Access.Business && delivery.Address.Audience == LiveNoticeAudience.Tenant
        && delivery.Address.Id == tenantId && delivery.Notice.CompanyId is null
        && await permissions.HasPermissionAsync(userId, Permissions.Integrations.Manage, cancellationToken)
        && await features.IsEnabledAsync(IntegrationsFeature.Key, cancellationToken);
}
