using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Comprueba el módulo, la cuenta y la membresía en la organización activa, sin conservar decisiones entre lecturas.</summary>
internal sealed class HelpdeskAccessGuard(IFeatureService features, ICurrentUser currentUser, IMemberReader members,
    IPermissionService permissions, ITenantContext tenantContext, IRequestCacheGenerations generations)
{
    internal static readonly Error Forbidden = Error.Forbidden("Http.Forbidden", "You do not have permission to access support requests.");

    public Task<Result<Guid>> CheckIntegrationAsync(CancellationToken ct) =>
        CheckCredentialAsync(Permissions.Helpdesk.Request, ct);

    public async Task<Result<HelpdeskReadAccess>> CheckReadAsync(bool all, bool allowIntegration, CancellationToken ct)
    {
        if (allowIntegration && currentUser.IntegrationCredentialId is not null)
        {
            var credential = await CheckCredentialAsync(all ? Permissions.Helpdesk.ReadAll : Permissions.Helpdesk.Request, ct);
            if (credential.IsFailure) return credential.Error;
            return new HelpdeskReadAccess(tenantContext.RequiredTenantId, null, credential.Value, all);
        }

        var member = await CheckMemberAsync(ct);
        if (member.IsFailure) return member.Error;
        if (all ? !member.Value.CanReadAll : !member.Value.CanRequest) return Forbidden;
        return new HelpdeskReadAccess(member.Value.TenantId, member.Value, null, member.Value.CanReadAll);
    }

    private async Task<Result<Guid>> CheckCredentialAsync(string permission, CancellationToken ct)
    {
        if (currentUser is not { Access: Access.Business, UserId: null, IntegrationCredentialId: { } id }
            || id == Guid.Empty || tenantContext.TenantKind != TenantKind.Business
            || tenantContext.TenantId is not { } tenantId || tenantId == Guid.Empty) return Forbidden;
        if (!await IsEnabledForDecisionAsync(ct)) return HelpdeskRequestErrors.NotFound;
        var grants = await permissions.GetIntegrationPermissionsAsync(id, ct);
        return grants.TenantId == tenantId && grants.Assigned.Contains(permission, StringComparer.Ordinal)
            ? id : Forbidden;
    }

    public async Task<Result<HelpdeskMemberAccess>> CheckRequesterAsync(CancellationToken ct)
    {
        var member = await CheckMemberAsync(ct);
        if (member.IsFailure) return member.Error;
        return member.Value.CanRequest ? member.Value : Forbidden;
    }

    internal Task<bool> AuthorActiveAsync(HelpdeskRequestScope scope, HelpdeskMemberAccess actor, CancellationToken ct) =>
        HelpdeskMemberResolver.AuthorActiveAsync(members, scope, actor, ct);

    public async Task<Result<HelpdeskMemberAccess>> CheckMemberAsync(CancellationToken ct)
    {
        if (currentUser.Access != Access.Business || currentUser.UserId is not { } userId || userId == Guid.Empty
            || currentUser.IntegrationCredentialId is not null || tenantContext.TenantId is not { } tenantId
            || tenantId == Guid.Empty || tenantContext.TenantKind != TenantKind.Business) return Forbidden;
        if (!await IsEnabledForDecisionAsync(ct)) return HelpdeskRequestErrors.NotFound;

        var member = await members.FindByUserIdAsync(userId, ct);
        if (member is not { Status: MemberStatus.Active, UserStatus: UserStatus.Active, PeriodId: { } periodId }
            || periodId == Guid.Empty || member.TenantId != tenantId || member.UserId != userId) return Forbidden;

        // El módulo precargó las generaciones de roles antes de la espera por la membresía.
        generations.RefreshOnNextRead();
        return HelpdeskMemberAccess.From(tenantId, userId, periodId, await permissions.GetOrganizationPermissionsAsync(userId, ct)) is { } access
            ? access : Forbidden;
    }

    private Task<bool> IsEnabledForDecisionAsync(CancellationToken ct)
    {
        // Otra copia pudo revocar el módulo o el rol desde el filtro HTTP, la lectura o la espera del bloqueo.
        generations.RefreshOnNextRead();
        return features.IsEnabledAsync(HelpdeskFeature.Key, ct);
    }
}
