using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Comprueba un rol de organización y sus decisores con los permisos vigentes.</summary>
internal sealed class FormActionRoleGuard(IRoleReader roles, IMemberNoticeReader members)
{
    internal async Task<IReadOnlyList<Guid>?> ApprovalRolesAsync(Guid userId, CancellationToken ct)
    {
        var held = await roles.ListOrganizationRoleIdsAsync(userId, ct);
        var grants = await roles.ListPermissionsByRoleAsync(held, ct);
        return grants.Values.Any(permissions => permissions.Contains(Permissions.Forms.ApprovalsDecide, StringComparer.Ordinal))
            ? held
            : null;
    }

    internal async Task<string?> ApprovalFailureAsync(Guid roleId, FormRecord record, bool submitterMayDecide, CancellationToken ct)
    {
        if (await roles.FindByIdAsync(roleId, ct) is not { Scope: RoleScope.Organization })
            return "RoleMissing";

        Guid[] excluded = submitterMayDecide ? []
            : [.. new[] { record.RespondentUserId, record.CorrectedByUserId }.OfType<Guid>().Distinct()];
        return await members.HasActiveRoleHolderWithPermissionAsync(roleId, Permissions.Forms.ApprovalsDecide, excluded, ct)
            ? null : "RoleWithoutMembers";
    }

    internal async Task<string?> RecipientFailureAsync(Guid userId, Guid? roleId, CancellationToken ct)
    {
        if ((await members.ListNoticeRecipientsAsync([userId], ct)).Count == 0)
            return roleId.HasValue ? "NoLongerInRole" : "NotMember";
        if (roleId is not { } expectedRoleId) return null;

        var held = await roles.ListOrganizationRoleIdsAsync(userId, ct);
        return held.Contains(expectedRoleId) ? null : "NoLongerInRole";
    }
}
