using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Services.Identity;
using ArquitecturaBaseMultitenant.Application.Services.OrganizationUsers;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Encola los avisos previstos a Dueños activos, usando contactos disponibles y seguros.</summary>
internal sealed class PlatformTenantNotifier(IPlatformReader reader, IUserRepository users,
    ILoginMethodRepository methods, AccountNoticeIssuer notices,
    OrganizationAvailableLoginMethodsResolver availableMethods, IEnumerable<IAccountNoticeChannel> channels,
    IEnumerable<ILoginCodeChannel> deliveryCapabilities, ILiveNoticeOutbox liveNotices)
{
    internal Task EnqueueRejectedAsync(Tenant tenant, CancellationToken ct)
    {
        StageChanged(tenant.Id);
        return EnqueueAsync(tenant, new AccountNotice.OrganizationRejected(tenant.Name), ct);
    }

    internal Task EnqueueApprovedAsync(Tenant tenant, Guid? stagedOwnerId, CancellationToken ct)
    {
        StageChanged(tenant.Id);
        return EnqueueAsync(tenant, new AccountNotice.OrganizationApproved(tenant.Name), ct, stagedOwnerId, useCurrentMethods: true);
    }

    private void StageChanged(Guid tenantId) =>
        liveNotices.Add(LiveNoticeAddress.Platform, new LiveNotice(LiveNoticeKind.PlatformOrganization, tenantId));

    internal Task EnqueuePageModerationAsync(Tenant tenant, bool blocked, CancellationToken ct) =>
        EnqueueAsync(tenant, new AccountNotice.PublicPageModerated(tenant.Name, blocked), ct);

    private async Task EnqueueAsync(Tenant tenant, AccountNotice notice, CancellationToken ct,
        Guid? stagedOwnerId = null, bool useCurrentMethods = false)
    {
        var ownerIds = await reader.ListActiveTenantOwnerIdsAsync(tenant.Id, ct);
        var availableTypes = new HashSet<LoginMethodType>();
        foreach (var capability in deliveryCapabilities)
            if (channels.Any(channel => channel.Key == capability.Key && channel.MethodType == capability.SupportedMethodType)
                && await capability.IsAvailableAsync(ct))
                availableTypes.Add(capability.SupportedMethodType);
        // El índice se actualiza con el commit. La aprobación ya preparó este Dueño en la misma UoW.
        foreach (var id in ownerIds.Concat(stagedOwnerId is { } staged ? [staged] : Array.Empty<Guid>()).Distinct())
        {
            var user = await users.GetByIdAsync(id, ct);
            if (user?.Status != UserStatus.Active) continue;
            var currentMethods = await methods.ListByUserIdAsync(id, ct);
            var primary = currentMethods
                .FirstOrDefault(method => method.IsPrimary && CanReceive(method, tenant.Id, availableTypes));
            IReadOnlyList<LoginMethod> recipients;
            if (primary is not null) recipients = [primary];
            else
            {
                // Aprobar conserva los métodos propios; rechazo y moderación usan el resolver de salida.
                var candidates = useCurrentMethods ? currentMethods : await availableMethods.ResolveAsync(id, tenant.Id, ct);
                recipients = candidates
                    .Where(method => CanReceive(method, tenant.Id, availableTypes)).ToArray();
            }
            await notices.EnqueueAsync(id, recipients, notice with { RecipientName = user.DisplayName },
                user.Culture, principalOnly: false, ct);
        }
    }

    private static bool CanReceive(LoginMethod method, Guid tenantId, HashSet<LoginMethodType> availableTypes)
    {
        if (method.VerifiedAtUtc is null || (method.ManagedByTenantId is not null && method.ManagedByTenantId != tenantId)
            || (method.Type == LoginMethodType.Google && method.ContactEmail is null)) return false;
        var type = method.Type == LoginMethodType.Google ? LoginMethodType.Email : method.Type;
        return availableTypes.Contains(type);
    }
}
