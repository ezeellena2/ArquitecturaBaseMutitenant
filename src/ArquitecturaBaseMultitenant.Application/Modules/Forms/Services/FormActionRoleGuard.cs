using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Comprueba un rol de organización y sus decisores con los permisos vigentes.</summary>
internal sealed class FormActionRoleGuard(IRoleReader roles, IMemberNoticeReader members, IFormApprovalReader approvals,
    IUserStatusReader accounts, ILoginMethodRepository accountLocks, IMemberRepository memberLocks)
{
    internal async Task<Result<bool>> LockApproverAsync(Guid userId, Guid recordId, CancellationToken ct)
    {
        // Conserva el orden de las bajas y los cambios de rol: cuenta, borrado y miembro antes de bloquear la respuesta.
        await accountLocks.LockUserAsync(userId, ct);
        var identity = await accounts.LockDeletionStatesAsync([userId], ct);
        if (identity.IsFailure) return identity.Error;
        if (identity.Value.Any(status => status.HasDeletionStarted) || await accounts.GetStatusAsync(userId, ct) != UserStatus.Active)
            return false;
        if (await memberLocks.GetByUserIdAsync(userId, ct) is not { } member) return false;
        // La decisión deja una novedad a quien cargó y su escritura bloquea a ese miembro. Van los dos acá y en orden: si dos personas se
        // aprueban a la vez lo que cargó la otra, ninguna espera con lo que la otra necesita.
        Guid[] ids = await approvals.FindRespondentAsync(recordId, ct) is { } respondent && respondent != userId
            && await memberLocks.GetByUserIdAsync(respondent, ct) is { } recipient ? [member.Id, recipient.Id] : [member.Id];
        foreach (var id in ids.Order()) await memberLocks.LockAsync(id, ct);
        return true;
    }

    internal async Task<IReadOnlyList<Guid>?> ApprovalRolesAsync(Guid userId, CancellationToken ct)
    {
        var held = await roles.ListOrganizationRoleIdsAsync(userId, ct);
        var grants = await roles.ListPermissionsByRoleAsync(held, ct);
        return grants.Values.Any(permissions => permissions.Contains(Permissions.Forms.ApprovalsDecide, StringComparer.Ordinal))
            ? held
            : null;
    }

    internal async Task<(Guid? PassedByUserId, string? Failure)> CheckApprovalAsync(Guid roleId, FormRecord record,
        bool submitterMayDecide, CancellationToken ct)
    {
        if (await roles.FindByIdAsync(roleId, ct) is not { Scope: RoleScope.Organization })
            return (null, "RoleMissing");

        var passedBy = record.SourceDocumentId is { } documentId ? await approvals.FindReviewerAsync(documentId, ct) : null;
        var excluded = new HashSet<Guid>();
        if (!submitterMayDecide)
        {
            if (record.RespondentUserId is { } respondent) excluded.Add(respondent);
            if (passedBy is { } reviewer) excluded.Add(reviewer);
            if (record.CorrectionOfRecordId.HasValue)
                excluded.UnionWith(await approvals.ListCorrectorsAsync(record.DefinitionId, record.Id, ct));
        }
        var eligible = await members.HasActiveRoleHolderWithPermissionAsync(roleId, Permissions.Forms.ApprovalsDecide, excluded, ct);
        return (passedBy, eligible ? null : "RoleWithoutMembers");
    }

    internal async Task<bool> ExcludesAsync(FormApprovalTask task, FormRecord record, Guid userId, CancellationToken ct) =>
        task.Excludes(userId, record) || (!task.SubmitterMayDecide && record.CorrectionOfRecordId.HasValue
            && await approvals.HasCorrectedAsync(record.DefinitionId, record.Id, userId, ct));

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
