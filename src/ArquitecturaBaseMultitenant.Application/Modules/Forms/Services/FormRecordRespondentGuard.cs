using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordRespondentGuard(IPermissionService permissions, IUserStatusReader users,
    IMemberReader members, ICompanyMembershipReader companyMemberships)
{
    public async Task<Result<IReadOnlyList<Guid>>> RevalidateAsync(
        StructuredRecipient respondent,
        FormAudience audience,
        CancellationToken ct)
    {
        if (respondent.Kind == StructuredRecipientKind.Member)
        {
            if (audience is not (FormAudience.Employees or FormAudience.Both))
            {
                return FormRecordErrors.NotAllowed;
            }

            if (respondent.UserId is not { } userId || userId == Guid.Empty)
            {
                return FormRecordErrors.NotAllowed;
            }

            if (await users.GetStatusAsync(userId, ct) != UserStatus.Active)
            {
                return FormRecordErrors.NotAllowed;
            }

            var member = await members.FindByUserIdAsync(userId, ct);
            if (member is null || member.Status != MemberStatus.Active)
            {
                return FormRecordErrors.NotAllowed;
            }

            if (!await permissions.HasPermissionAsync(userId, Permissions.Forms.RecordsCreate, ct))
            {
                return FormRecordErrors.NotAllowed;
            }

            var activeCompanies = await companyMemberships.ListActiveForUserAsync(userId, ct);
            return Result.Success<IReadOnlyList<Guid>>([.. activeCompanies.Select(c => c.CompanyId)]);
        }

        if (respondent.Kind == StructuredRecipientKind.Contact)
        {
            if (audience is not (FormAudience.Customers or FormAudience.Both)
                || respondent.ContactId is not { } contactId
                || contactId == Guid.Empty)
            {
                return FormRecordErrors.NotAllowed;
            }

            return Result.Success<IReadOnlyList<Guid>>([]);
        }

        return FormRecordErrors.NotAllowed;
    }

    public async Task<Result<HashSet<(Guid CatalogId, Guid MemberId)>>> LockMemberChoicePrivacyAsync(
        IReadOnlyList<FormDraftQuestion> rowQuestions,
        ILookup<Guid, StructuredCapturedValue> byField,
        IReadOnlyDictionary<Guid, FormCatalog> loadedCatalogs,
        CancellationToken ct)
    {
        var memberChoices = rowQuestions
            .Where(question => question.CatalogId is { } id && loadedCatalogs.GetValueOrDefault(id)?.Source == FormCatalogSource.Members)
            .SelectMany(question => byField[question.FieldId].SelectMany(value => value.Choices ?? [])
                .Select(choice => (CatalogId: question.CatalogId!.Value, MemberId: choice.ChoiceId)))
            .ToHashSet();
        if (memberChoices.Count == 0) return new HashSet<(Guid, Guid)>();

        var userIds = await members.ListUserIdsByMemberIdAsync([.. memberChoices.Select(choice => choice.MemberId).Distinct()], ct);
        // Si la captura gana el lock, la baja limpiará su fila. Si la baja ya reclamó la cuenta, la captura sella la opción sin nombre.
        var states = await users.LockDeletionStatesAsync([.. userIds.Values.Distinct()], ct);
        if (states.IsFailure) return states.Error;

        var visibleAccounts = states.Value.Where(state => !state.HasDeletionStarted).Select(state => state.UserId).ToHashSet();
        memberChoices.RemoveWhere(choice => userIds.TryGetValue(choice.MemberId, out var userId) && visibleAccounts.Contains(userId));
        return memberChoices;
    }
}
