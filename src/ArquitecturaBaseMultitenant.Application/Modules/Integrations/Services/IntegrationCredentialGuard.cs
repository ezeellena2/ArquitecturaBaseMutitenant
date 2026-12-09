using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Controla la delegación en el lugar donde vale el rol; se vuelve a leer después de tomar sus locks.</summary>
internal sealed class IntegrationCredentialGuard(IRoleReader roles, IRoleRepository roleLocks,
    IIntegrationCredentialReader credentials, DelegationPermissionsResolver delegations, ICurrentUser currentUser)
{
    internal async Task<Result<IntegrationCredentialAssignmentPlan>> CheckAssignmentsAsync(Guid credentialId,
        IReadOnlyList<IntegrationCredentialRole> saved, IReadOnlyList<IntegrationCredentialRoleInput> requested,
        CancellationToken cancellationToken)
    {
        var desiredKeys = requested.Select(role => (RoleId: role.RoleId!.Value, role.CompanyId)).Distinct().ToArray();
        var savedKeys = saved.Select(role => (role.RoleId, role.CompanyId)).ToHashSet();
        var companyIds = desiredKeys.Select(role => role.CompanyId).OfType<Guid>().Distinct().ToArray();
        var roleIds = desiredKeys.Select(role => role.RoleId).Concat(saved.Select(role => role.RoleId)).Distinct().ToArray();
        var definitions = await LockAndReadRolesAsync(roleIds, cancellationToken);
        var companies = await credentials.ListActiveCompaniesByIdsAsync(companyIds, cancellationToken);
        if (companies.Count != companyIds.Length) return CompanyErrors.NotFound;
        var companyNames = companies.ToDictionary(company => company.Id, company => company.Name);
        var additions = new List<IntegrationCredentialRole>();
        var resultRows = new List<IntegrationCredentialRoleRow>();
        foreach (var key in desiredKeys)
        {
            if (!definitions.TryGetValue(key.RoleId, out var role)) return RoleErrors.NotFound;
            var assignment = IntegrationCredentialRole.Assign(credentialId, key.RoleId, role.Scope, role.CompanyId,
                role.Name, key.CompanyId);
            if (assignment.IsFailure) return ScopeError(assignment.Error);
            if (!savedKeys.Contains(key)) additions.Add(assignment.Value);
            resultRows.Add(new(role.Id, role.Name, key.CompanyId,
                key.CompanyId is { } companyId ? companyNames[companyId] : null));
        }

        var removed = saved.Where(row => !desiredKeys.Contains((row.RoleId, row.CompanyId))).ToArray();
        var changed = additions.Concat(removed);
        if (!await CanDelegateAsync(changed, definitions, cancellationToken)) return RoleErrors.PermissionsNotHeld;
        return new IntegrationCredentialAssignmentPlan(additions, removed, resultRows);
    }

    internal async Task<Result> CheckSecretControlAsync(IReadOnlyList<IntegrationCredentialRole> assigned,
        CancellationToken cancellationToken)
    {
        var rolesById = await LockAndReadRolesAsync([.. assigned.Select(row => row.RoleId).Distinct()], cancellationToken);
        return await CanDelegateAsync(assigned, rolesById, cancellationToken)
            ? Result.Success() : RoleErrors.PermissionsNotHeld;
    }

    internal async Task<IReadOnlyList<string>?> ReadGrantableAsync(Guid? companyId, CancellationToken cancellationToken)
    {
        if (currentUser.Access == Access.Platform) return null;
        var held = await delegations.ReadHeldAsync(cancellationToken);
        return companyId is null ? [.. OrganizationDelegationPolicy.InOrganization(held)]
            : [.. OrganizationDelegationPolicy.InCompany(held, companyId)];
    }

    private async Task<IReadOnlyDictionary<Guid, RoleRow>> LockAndReadRolesAsync(Guid[] roleIds,
        CancellationToken cancellationToken)
    {
        await roleLocks.LockForAssignmentAsync(roleIds, cancellationToken);
        return (await roles.ListByIdsAsync(roleIds, cancellationToken)).ToDictionary(role => role.Id);
    }

    private async Task<bool> CanDelegateAsync(IEnumerable<IntegrationCredentialRole> changed,
        IReadOnlyDictionary<Guid, RoleRow> rolesById, CancellationToken cancellationToken)
    {
        if (currentUser.Access == Access.Platform) return true;
        var grants = changed.Where(row => rolesById.ContainsKey(row.RoleId))
            .Select(row => new RoleGrant(rolesById[row.RoleId].Permissions, row.CompanyId)).ToArray();
        if (grants.Length == 0) return true;
        return OrganizationDelegationPolicy.CanChangeRoles(await delegations.ReadHeldAsync(cancellationToken), grants);
    }

    private static Error ScopeError(Error error) => error == IntegrationCredentialErrors.OwnerRoleNotAllowed
        ? error : error with { Type = ErrorType.UnprocessableEntity };
}

internal sealed record IntegrationCredentialAssignmentPlan(IReadOnlyList<IntegrationCredentialRole> Additions,
    IReadOnlyList<IntegrationCredentialRole> Removals, IReadOnlyList<IntegrationCredentialRoleRow> Roles);
