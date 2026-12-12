using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormEmailRecipientBuilder(IMemberNoticeReader members, FormActionRoleGuard roles, IFormReader records,
    ITenantSettingsReader settings)
{
    internal async Task<(IReadOnlyList<FormEmailTarget> Targets, string? Failure)> BuildAsync(FormActionContext context, CancellationToken ct)
    {
        var target = context.Action.EmailRecipient ?? throw new InvalidOperationException("An email action requires a recipient.");
        if (target.Kind == FormEmailRecipientKind.Role && target.RoleId is { } roleId)
        {
            var (roleMembers, roleFailure) = await roles.ResolveNoticeRoleAsync(roleId, ct);
            return ([.. roleMembers.Select(FromMember)], roleFailure);
        }
        if (target.Kind == FormEmailRecipientKind.Member && target.UserId is { } user)
            return await MemberAsync(user, ct);
        if (target.Kind == FormEmailRecipientKind.Submitter && context.Record.RespondentUserId is { } submitter)
            return await MemberAsync(submitter, ct);

        var preferences = await settings.FindCurrentAsync(ct) ?? throw new InvalidOperationException("The form email requires an organization.");
        var raw = target.Kind == FormEmailRecipientKind.Answer && target.FieldId is { } field && !context.Record.HiddenFieldIds.Contains(field)
            ? (await records.ListRecordsByIdsAsync([context.Record.Id], ct)).SingleOrDefault()?.Values
                .FirstOrDefault(value => value.FieldId == field)?.TextValue
            : target.Address;
        var address = Email.Create(raw);
        var contactId = target.Kind == FormEmailRecipientKind.Submitter ? context.Record.RespondentContactId : null;
        var kind = contactId.HasValue ? FormActionRecipientKind.Contact : FormActionRecipientKind.Address;
        var failure = address.IsSuccess ? null : target.Kind == FormEmailRecipientKind.Answer ? "NoAnswer" : "NoEmail";
        return ([new FormEmailTarget(kind, null, contactId, address.IsSuccess ? address.Value.Value : null,
            preferences.DefaultCulture, preferences.DefaultTimeZoneId, failure)], null);
    }

    internal async Task<IReadOnlyDictionary<Guid, FormEmailTarget>> RefreshMembersAsync(IReadOnlyCollection<Guid> userIds,
        Guid? roleId, CancellationToken ct) =>
        (await roles.CurrentRecipientsAsync(userIds, roleId, ct)).ToDictionary(member => member.UserId, FromMember);

    private async Task<(IReadOnlyList<FormEmailTarget>, string?)> MemberAsync(Guid userId, CancellationToken ct)
    {
        var member = (await members.ListNoticeRecipientsAsync([userId], ct)).SingleOrDefault();
        return member is null ? ([], "NotMember") : ([FromMember(member)], null);
    }

    private static FormEmailTarget FromMember(MemberNoticeRow member) =>
        new(FormActionRecipientKind.Member, member.UserId, null, member.VerifiedEmail?.Value, member.Culture, member.TimeZoneId,
            member.VerifiedEmail is null ? "NoEmail" : null);
}

internal sealed record FormEmailTarget(FormActionRecipientKind Kind, Guid? UserId, Guid? ContactId, string? Address,
    string Culture, string TimeZoneId, string? FailureCode)
{
    public override string ToString() => nameof(FormEmailTarget);
}
