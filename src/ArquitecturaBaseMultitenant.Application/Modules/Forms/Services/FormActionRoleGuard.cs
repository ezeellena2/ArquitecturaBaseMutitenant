using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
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

    internal Task<IReadOnlyList<MemberNoticeRow>> CurrentRecipientsAsync(IReadOnlyCollection<Guid> ids, Guid? roleId, CancellationToken ct) =>
        members.ListNoticeRecipientsAsync(ids, roleId, ct);

    internal async Task<(IReadOnlyList<MemberNoticeRow> Members, string? Failure)> ResolveNoticeRoleAsync(Guid roleId, CancellationToken ct)
    {
        if (await roles.FindByIdAsync(roleId, ct) is not { Scope: RoleScope.Organization }) return ([], "RoleMissing");
        var recipients = new List<MemberNoticeRow>();
        Guid? after = null;
        while (true)
        {
            var page = await members.ListRoleNoticeRecipientsAsync(roleId, after, PagedRequest.MaxPageSize, ct);
            recipients.AddRange(page);
            if (page.Count < PagedRequest.MaxPageSize) break;
            after = page[^1].UserId;
        }
        return (recipients, recipients.Count == 0 ? "RoleWithoutMembers" : null);
    }

    internal async Task<string?> RecipientFailureAsync(Guid userId, Guid? roleId, CancellationToken ct) =>
        (await CurrentRecipientsAsync([userId], roleId, ct)).Count == 0 ? RecipientFailure(roleId) : null;

    internal static string RecipientFailure(Guid? roleId) => roleId.HasValue ? FormActionRecipient.NoLongerInRoleFailureCode : "NotMember";
}
