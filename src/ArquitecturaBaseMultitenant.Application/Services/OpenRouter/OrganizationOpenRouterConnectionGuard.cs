using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Autoriza la administración de la conexión de la organización activa.</summary>
internal sealed class OrganizationOpenRouterConnectionGuard(ICurrentUser user, ITenantContext tenant,
    IOrganizationOpenRouterSession session, IAccessStatusCache status, ITenantStatusCache tenants, IMemberReader members,
    IPermissionService permissions, IRequestCacheGenerations generations)
{
    /// <summary>Al volver de una espera, bajo bloqueo o al entregar, conservar siempre el actor inicial.</summary>
    internal async Task<Result<OrganizationOpenRouterActor>> AuthorizeAsync(bool recent, CancellationToken ct,
        OrganizationOpenRouterActor? expected = null)
    {
        ct.ThrowIfCancellationRequested();
        if (user.UserId is not { } id || id == Guid.Empty || tenant.TenantId is not { } organization
            || organization == Guid.Empty || !Matches(id, organization)) return AccessErrors.Wrong;

        var proof = await session.ReadAsync(recent, ct);
        ct.ThrowIfCancellationRequested();
        if (proof.IsFailure) return proof.Error;
        var actor = proof.Value;
        if (actor.UserId != id || actor.OrganizationId != organization || actor.SessionId == Guid.Empty
            || actor.PeriodId == Guid.Empty || expected is not null && actor != expected
            || !Matches(id, organization)) return AccessErrors.Wrong;

        var authorized = await CanManageAsync(actor, ct);
        ct.ThrowIfCancellationRequested();
        if (!authorized || !Matches(id, organization)) return AccessErrors.Wrong;

        // La prueba reciente pudo vencer mientras se leían la membresía y los permisos.
        var current = await session.ReadAsync(recent, ct);
        ct.ThrowIfCancellationRequested();
        if (current.IsFailure) return current.Error;
        return current.Value == actor && Matches(id, organization) ? actor : AccessErrors.Wrong;
    }

    private async Task<bool> CanManageAsync(OrganizationOpenRouterActor actor, CancellationToken ct)
    {
        var id = actor.UserId;
        var organization = actor.OrganizationId;
        // La organización o la cuenta pudieron suspenderse en otra réplica durante la espera.
        generations.RefreshOnNextRead();
        if (await status.GetUserStatusAsync(id, ct) != UserStatus.Active
            || await tenants.GetStatusAsync(organization, ct) != TenantStatus.Active
            || await status.GetMemberStatusAsync(id, organization, TenantKind.Business, ct) != MemberStatus.Active
            || !Matches(id, organization)) return false;
        var member = await members.FindByUserIdAsync(id, ct);
        if (member is not { Status: MemberStatus.Active, UserStatus: UserStatus.Active }
            || member.UserId != id || member.TenantId != organization || member.PeriodId != actor.PeriodId
            || !Matches(id, organization)) return false;

        generations.RefreshOnNextRead();
        var granted = await permissions.GetOrganizationPermissionsAsync(id, ct);
        return granted.Contains(Permissions.Settings.Manage, StringComparer.Ordinal);
    }

    private bool Matches(Guid id, Guid organization) =>
        user is { Access: Access.Business, IntegrationCredentialId: null, PlatformSessionId: null }
        && user.UserId == id && tenant.TenantKind == TenantKind.Business && tenant.TenantId == organization;
}
