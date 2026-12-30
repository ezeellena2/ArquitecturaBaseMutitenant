using ArquitecturaBaseMultitenant.Application.Common.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Comprueba quién puede decidir en la app sobre el permiso de un teléfono o vínculo.
/// No sustituye la elegibilidad del canal ni la aceptación del aviso. El escritor aporta los datos bajo bloqueo.
/// </summary>
internal sealed class WhatsAppAssistantConsentGuard(ICurrentUser user, ITenantContext tenant, IExecutionActorContext actors,
    IExecutionActorFactory identity, IMemberReader members, IPermissionService permissions,
    IRequestCacheGenerations generations, TimeProvider clock)
{
    internal async Task<bool> OwnsPhoneAsync(Guid periodId, Guid phoneId, LoginMethod method, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(method);
        return phoneId != Guid.Empty && method.Id == phoneId && method.Type == LoginMethodType.Phone
            && method.VerifiedAtUtc is { Kind: DateTimeKind.Utc } verified && verified <= clock.GetUtcNow().UtcDateTime
            && tenant.TenantId is { } organization && await OwnsMembershipAsync(organization, method.UserId, periodId, ct);
    }

    // Cortar el permiso propio no exige seguir en posesión del dispositivo ni poder usar el Asistente.
    internal Task<bool> OwnsMembershipAsync(Guid organizationId, Guid ownerId, Guid periodId, CancellationToken ct) =>
        InSessionAsync(ownerId, Access.Business, organizationId, async token =>
        {
            if (periodId == Guid.Empty) return false;
            var member = await members.FindByUserIdAsync(ownerId, token);
            return member is { Status: MemberStatus.Active, UserStatus: UserStatus.Active }
                && member.TenantId == organizationId && member.UserId == ownerId && member.PeriodId == periodId;
        }, ct);

    internal Task<bool> OwnsLinkAsync(WhatsAppConversationLink link, bool allowing, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(link);
        return InSessionAsync(link.AccountId, Access.Consumer, link.ConsumerTenantId, _ => Task.FromResult(
            ActivePartyPolicy.Require(tenant, link, Party.Consumer).IsSuccess
            && (!allowing || link.State == WhatsAppConversationLinkState.Linked)), ct);
    }

    internal async Task<bool> CanRevokeMemberAsync(MemberPeriodRow target, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (tenant.TenantId is not { } organization || user.UserId is not { } manager || manager == target.UserId
            || target.UserId == Guid.Empty || target.MemberId == Guid.Empty || target.PeriodId == Guid.Empty) return false;

        return await InSessionAsync(manager, Access.Business, organization, async token =>
        {
            var current = await members.ListByPeriodIdsAsync([target.PeriodId], token);
            token.ThrowIfCancellationRequested();
            if (current is not [var member] || member != target || tenant.TenantId != organization) return false;
            // Otra réplica pudo retirar users.manage después del primer control de esta petición.
            generations.RefreshOnNextRead();
            var grants = await permissions.GetBusinessPermissionsAsync(manager, token);
            return grants.TenantId == organization && grants.Organization.Contains(Permissions.Users.Manage, StringComparer.Ordinal);
        }, ct);
    }

    private async Task<bool> InSessionAsync(Guid owner, Access access, Guid space,
        Func<CancellationToken, Task<bool>> check, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var kind = access == Access.Business ? TenantKind.Business : TenantKind.Personal;
        if (owner == Guid.Empty || space == Guid.Empty || user.SessionStartedAtUtc is not { Kind: DateTimeKind.Utc } started
            || started <= DateTime.MinValue || started > clock.GetUtcNow().UtcDateTime || !Current()) return false;
        var captured = await identity.CaptureAsync(ct);
        ct.ThrowIfCancellationRequested();
        if (captured.IsFailure || !Current()) return false;
        var signed = captured.Value;
        if (signed.OwnerUserId != owner || signed.Access != access || signed.SessionStartedAtUtc != started
            || signed.TenantId != space || signed.TenantKind != kind) return false;
        var allowed = await check(ct);
        ct.ThrowIfCancellationRequested();
        return allowed && Current();

        bool Current() => user.UserId == owner && user.Access == access && user.SessionStartedAtUtc == started
            && user.IntegrationCredentialId is null && actors.Actor is null && tenant.TenantId == space && tenant.TenantKind == kind;
    }
}
