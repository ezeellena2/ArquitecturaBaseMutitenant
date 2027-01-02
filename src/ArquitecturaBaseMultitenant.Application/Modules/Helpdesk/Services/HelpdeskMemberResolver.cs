using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>La membresía activa de quien propone, para las fuentes que solo leen. Al guardar decide <see cref="HelpdeskAccessGuard"/>.</summary>
internal sealed class HelpdeskMemberResolver(ICurrentUser user, ITenantContext tenant, IMemberReader members, IPermissionService permissions)
{
    internal async Task<HelpdeskMemberAccess?> FindAsync(CancellationToken ct)
    {
        if (user is not { Access: Access.Business, UserId: { } id, IntegrationCredentialId: null }
            || tenant.TenantKind != TenantKind.Business || tenant.TenantId is not { } organization) return null;
        var member = await members.FindByUserIdAsync(id, ct);
        return member is { Status: MemberStatus.Active, UserStatus: UserStatus.Active, PeriodId: { } period }
            && period != Guid.Empty && member.UserId == id && member.TenantId == organization
            ? HelpdeskMemberAccess.From(organization, id, period, await permissions.GetOrganizationPermissionsAsync(id, ct)) : null;
    }

    internal Task<bool> AuthorActiveAsync(HelpdeskRequestScope scope, HelpdeskMemberAccess actor, CancellationToken ct) =>
        AuthorActiveAsync(members, scope, actor, ct);

    /// <summary>Si el autor original sigue en el mismo período. Sin él, contesta quien ve todos los pedidos.</summary>
    internal static async Task<bool> AuthorActiveAsync(IMemberReader members, HelpdeskRequestScope scope, HelpdeskMemberAccess actor,
        CancellationToken ct)
    {
        if (scope.AuthorId is not { } id || scope.AuthorPeriodId is not { } period) return false;
        if (actor.UserId == id) return actor.PeriodId == period;
        if (!actor.CanReadAll) return true;
        var author = await members.FindByUserIdAsync(id, ct);
        return author is { Status: MemberStatus.Active, UserStatus: UserStatus.Active }
            && author.TenantId == scope.TenantId && author.UserId == id && author.PeriodId == period;
    }
}
