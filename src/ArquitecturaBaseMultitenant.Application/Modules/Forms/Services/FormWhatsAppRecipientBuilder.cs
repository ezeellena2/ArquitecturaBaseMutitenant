using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormWhatsAppRecipientBuilder(IMemberNoticeReader members, IRoleReader roles, IFormReader records,
    ITenantSettingsReader settings, IStructuredRecordActionChannel channel)
{
    internal async Task<(IReadOnlyList<FormWhatsAppTarget> Recipients, string? Failure)> BuildAsync(FormActionContext context, CancellationToken ct)
    {
        var action = context.Action;
        if (action.Kind == FormRuleActionKind.NotifyRole && action.RoleId is { } roleId)
            return await RoleAsync(roleId, ct);
        var userId = action.Kind == FormRuleActionKind.NotifyMember ? action.UserId
            : action.Kind == FormRuleActionKind.NotifySubmitter ? context.Record.RespondentUserId : null;
        if (userId is { } user)
        {
            var active = (await members.ListNoticeRecipientsAsync([user], ct)).SingleOrDefault();
            return active is null ? ([], "NotMember") : ([Member(active)], null);
        }

        var contact = action.Kind == FormRuleActionKind.SendCustomerPdf
            ? await SelectedContactAsync(context, ct) : context.Record.RespondentContactId;
        if (contact is null) return ([], action.Kind == FormRuleActionKind.SendCustomerPdf ? "NoContact" : null);
        var preferences = await settings.FindCurrentAsync(ct) ?? throw new InvalidOperationException("The notice requires an organization.");
        var recipient = StructuredRecipient.Contact(contact.Value);
        var reach = await channel.GetReachAsync(recipient, ct);
        return ([new(recipient, reach.AccountCulture ?? preferences.DefaultCulture, preferences.DefaultTimeZoneId)], null);
    }

    private async Task<(IReadOnlyList<FormWhatsAppTarget>, string?)> RoleAsync(Guid roleId, CancellationToken ct)
    {
        if (await roles.FindByIdAsync(roleId, ct) is not { Scope: RoleScope.Organization }) return ([], "RoleMissing");
        var result = new List<FormWhatsAppTarget>();
        Guid? after = null;
        do
        {
            var page = await members.ListRoleNoticeRecipientsAsync(roleId, after, PagedRequest.MaxPageSize, ct);
            result.AddRange(page.Select(Member));
            if (page.Count < PagedRequest.MaxPageSize) break;
            after = page[^1].UserId;
        } while (true);
        return (result, result.Count == 0 ? "RoleWithoutMembers" : null);
    }

    private async Task<Guid?> SelectedContactAsync(FormActionContext context, CancellationToken ct)
    {
        if (context.Action.FieldId is not { } fieldId || context.Record.HiddenFieldIds.Contains(fieldId)) return null;
        var snapshot = (await records.ListRecordsByIdsAsync([context.Record.Id], ct)).SingleOrDefault();
        return snapshot?.Values.FirstOrDefault(value => value.FieldId == fieldId)?.ChoiceId;
    }

    private static FormWhatsAppTarget Member(MemberNoticeRow row) => new(StructuredRecipient.Member(row.UserId), row.Culture, row.TimeZoneId);
}

internal sealed record FormWhatsAppTarget(StructuredRecipient Recipient, string Culture, string TimeZoneId);
