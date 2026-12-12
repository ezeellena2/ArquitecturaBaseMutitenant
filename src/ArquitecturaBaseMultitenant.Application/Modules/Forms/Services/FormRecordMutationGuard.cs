using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordMutationGuard(ICurrentUser currentUser, IMemberReader members, IUserStatusReader identities, IRoleReader roles)
{
    internal static Result<string> ValidateReason(string? reason)
    {
        var clean = TextNormalizer.Clean(reason);
        if (clean is null) return FieldErrors.On(FormRecordErrors.ReasonRequired, nameof(reason));
        return clean.Length > TextLimits.Description ? FieldErrors.On(FormRecordErrors.ReasonTooLong, nameof(reason)) : clean;
    }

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
        return record.State switch
        {
            FormRecordState.Superseded => FormRecordErrors.Superseded,
            FormRecordState.Voided => FormRecordErrors.AlreadyVoided,
            FormRecordState.Approved when own => FormRecordErrors.NotCorrectable,
            _ => null,
        };
    }

    internal async Task<bool> CanChangeAsync(Guid? respondentId, FormRecordState state, bool own, CancellationToken ct)
    {
        if (state is FormRecordState.Voided or FormRecordState.Superseded
            || currentUser is not { Access: Access.Business, UserId: { } userId }) return false;
        var grants = await FindGrantsAsync(userId, ct);
        return (!own && grants.Correct) || (grants.Create && respondentId == userId && state != FormRecordState.Approved);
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
