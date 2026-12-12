using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class PersonalWhatsAppMembershipResolver(IUserTenantAccessReader accesses, IPlatformTenantFeatureAvailability features)
{
    public async Task<IReadOnlyList<UserTenantAccessRow>> ListAsync(Guid accountId, CancellationToken ct)
    {
        var organizations = new List<UserTenantAccessRow>();
        foreach (var access in await accesses.ListForUserAsync(accountId, ct))
            if (IsVisible(access) && await features.IsBusinessModuleEnabledAsync(access.TenantId, WhatsAppFeature.Key, ct))
                organizations.Add(access);
        return organizations;
    }

    public async Task<UserTenantAccessRow?> FindActiveAsync(Guid accountId, Guid organizationId, CancellationToken ct)
    {
        var membership = (await accesses.ListForUserAsync(accountId, ct)).FirstOrDefault(access => access.TenantId == organizationId);
        return membership is { TenantStatus: TenantStatus.Active } && IsVisible(membership)
            && await features.IsBusinessModuleEnabledAsync(organizationId, WhatsAppFeature.Key, ct) ? membership : null;
    }

    private static bool IsVisible(UserTenantAccessRow access) => access.Kind == TenantKind.Business
        && access.MemberStatus == MemberStatus.Active && access.TenantStatus is TenantStatus.Active or TenantStatus.Suspended;
}
