using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordMutationGuard(ICurrentUser currentUser, IMemberReader members, IUserStatusReader identities, IRoleReader roles)
{
    internal async Task<Result<Guid>> AuthorizeAsync(bool own, bool lockAccount, CancellationToken ct)
    {
        if (currentUser is not { Access: Access.Business, UserId: { } userId }) return FormRecordErrors.NotAllowed;
        if (lockAccount)
        {
            var locked = await identities.LockDeletionStatesAsync([userId], ct);
            if (locked.IsFailure) return locked.Error;
            if (locked.Value.Any(account => account.HasDeletionStarted)) return FormRecordErrors.NotAllowed;
        }

        var grants = await FindGrantsAsync(userId, ct);
        return (own ? grants.Create : grants.Correct) ? userId : FormRecordErrors.NotAllowed;
    }

    internal static Error? CheckRecord(FormRecord record, Guid formId, Guid actor, bool own)
    {
        if (record.DefinitionId != formId || (own && record.RespondentUserId != actor)) return FormRecordErrors.NotFound;
        return FormRecordMutationPolicy.CheckState(record.State, own);
    }

    internal async Task<bool> CanChangeAsync(Guid? respondentId, FormRecordState state, bool own, CancellationToken ct)
    {
        if (FormRecordMutationPolicy.CheckState(state, own: false) is not null
            || currentUser is not { Access: Access.Business, UserId: { } userId }) return false;
        var grants = await FindGrantsAsync(userId, ct);
        return (!own && grants.Correct) || (grants.Create && respondentId == userId
            && FormRecordMutationPolicy.CheckState(state, own: true) is null);
    }

    private async Task<(bool Create, bool Correct)> FindGrantsAsync(Guid userId, CancellationToken ct)
    {
        if (await identities.GetStatusAsync(userId, ct) != UserStatus.Active
            || (await members.FindByUserIdAsync(userId, ct))?.Status != MemberStatus.Active) return default;
        var held = await roles.ListOrganizationRoleIdsAsync(userId, ct);
        var grants = (await roles.ListPermissionsByRoleAsync(held, ct)).Values.SelectMany(permissions => permissions)
            .ToHashSet(StringComparer.Ordinal);
        return (grants.Contains(Permissions.Forms.RecordsCreate),
            grants.Contains(Permissions.Forms.RecordsCorrect) && grants.Contains(Permissions.Forms.RecordsRead));
    }
}
