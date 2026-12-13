using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRecordWorkflowBuilder(IRoleReader roles, FormRecordRespondentResolver respondents,
    FormActionRetryGuard retry, FormApprovalAccessGuard approvals, ICurrentUser viewer, IPayloadProtector protector,
    IFormDocumentReviewReader documentReviews, IStructuredInboxAccess inboxes)
{
    internal async Task<FormRecordWorkflowResponse> BuildAsync(FormRecordWorkflowRow row, FormRuleSet? revision,
        IReadOnlyDictionary<Guid, FormActionRecipientDeliveryRow> deliveries, CursorResult<FormWorkflowDeliveryEventRow> events,
        CancellationToken ct)
    {
        var definitions = (revision?.ReadRules() ?? []).SelectMany(rule => rule.Actions).ToDictionary(action => action.Id, action => action.Definition);
        var document = row.Record.SourceDocumentId is { } documentId ? await documentReviews.FindAsync(documentId, ct) : null;
        var context = await LoadContextAsync(row, definitions, deliveries, events.Items, document?.ReviewedByUserId, ct);
        var approval = await DescribeApprovalAsync(row, context, ct);
        var activity = new List<FormWorkflowActivityResponse>(row.Executions.Count + 4);
        if (document is { ReviewedAtUtc: { } passedAt, ReviewedByUserId: { } passedBy })
        {
            var detail = await inboxes.CanAttendAsync(document.SourceInbox, ct) ? (Guid?)document.Id : null;
            activity.Add(History(FormWorkflowMoment.Received, FormWorkflowActivityKind.DocumentPass, passedAt, Actor(context, passedBy), null)
                with
            { DocumentId = detail });
        }
        AddDecisions(row, approval, context, activity);
        foreach (var execution in row.Executions)
            activity.Add(await DescribeActionAsync(row.Record, execution, definitions.GetValueOrDefault(execution.ActionId), context, ct));

        var latestPdf = row.Documents.Count == 0 ? null : new FormWorkflowPdfResponse(row.Documents[0].CreatedAtUtc);
        return new FormRecordWorkflowResponse(revision?.Revision, approval, [.. activity.OrderBy(item => item.AtUtc)], latestPdf)
        {
            DeliveryHistory = new CursorResult<FormWorkflowDeliveryEventResponse>([.. events.Items.Select(item =>
                new FormWorkflowDeliveryEventResponse(item.Id, item.Kind, MomentOf(item.Event),
                    item.ExecutionId, item.RecipientId, Actor(context, item.ActorUserId), item.AtUtc))], events.NextCursor, events.HasMore),
        };
    }

    private async Task<WorkflowContext> LoadContextAsync(FormRecordWorkflowRow row, IReadOnlyDictionary<Guid, FormRuleAction> definitions,
        IReadOnlyDictionary<Guid, FormActionRecipientDeliveryRow> deliveries, IReadOnlyList<FormWorkflowDeliveryEventRow> events,
        Guid? passedBy, CancellationToken ct)
    {
        var roleIds = definitions.Values.Select(RoleId).Prepend(row.Approval?.RoleId).OfType<Guid>().Distinct().ToArray();
        var roleRows = roleIds.Length == 0 ? [] : await roles.ListByIdsAsync(roleIds, ct);
        var names = await respondents.FindNamesAsync(NamesToRead(row, deliveries, events)
            .Append((FormRespondentKind.Member, passedBy)), ct);
        var canRetry = FormActionRetryGuard.IsCurrent(row.Record) && await retry.FindActorAsync(ct) is not null
            && await retry.IsModuleEnabledAsync(ct);
        return new WorkflowContext(roleRows.ToDictionary(role => role.Id, role => role.Name), names, deliveries,
            row.Recipients.ToLookup(recipient => recipient.ExecutionId), row.Documents.ToLookup(document => document.ExecutionId), canRetry);
    }

    private async Task<FormWorkflowApprovalResponse?> DescribeApprovalAsync(FormRecordWorkflowRow row, WorkflowContext context, CancellationToken ct)
    {
        if (row.Approval is not { } approval) return null;
        var record = row.Record;
        var canDecide = approval.State == FormApprovalState.Open && record.State == FormRecordState.PendingApproval
            && FormActionRetryGuard.IsCurrent(record) && viewer.UserId is { } userId
            && !approval.Excludes(userId, record)
            && await approvals.FindViewerAsync(userId, canReadRecords: true, ct) is { } allowed && allowed.RoleIds.Contains(approval.RoleId);
        var name = context.RoleNames.GetValueOrDefault(approval.RoleId) ?? UnknownName();
        var decidedBy = approval.DecidedAtUtc is { } atUtc ? new FormWorkflowActorResponse(Actor(context, approval.DecidedByUserId), atUtc) : null;
        return new FormWorkflowApprovalResponse(approval.Id, approval.State, name, approval.RequestedAtUtc, canDecide,
            approval.RejectReasonRequired, decidedBy, approval.Reason);
    }

    private async Task<FormWorkflowActivityResponse> DescribeActionAsync(FormRecord record, FormActionExecution execution,
        FormRuleAction? definition, WorkflowContext context, CancellationToken ct)
    {
        var canRetry = context.CanRetry && retry.HasEffect(execution.Kind) && (execution.State == FormActionExecutionState.Uncertain
            || FormActionRetryGuard.IsTechnicalFailure(execution)
            || (FormActionRetryGuard.IsFailedApproval(execution) && await retry.HasApprovalDecidersAsync(record, definition, ct)));
        var last = execution.LastRequestKind is { } kind && execution.LastRequestedAtUtc is { } requestedAt
            ? new FormExecutionLastRequestResponse(kind, Actor(context, execution.LastRequestedByUserId), requestedAt) : null;
        var roleName = definition is not null && RoleId(definition) is { } id ? context.RoleNames.GetValueOrDefault(id) : null;
        var recipients = new List<FormWorkflowRecipientResponse>();
        foreach (var recipient in context.Recipients[execution.Id])
            recipients.Add(await DescribeRecipientAsync(recipient, execution, context, ct));
        return new FormWorkflowActivityResponse(MomentOf(execution.Event), execution.CreatedAtUtc, FormWorkflowActivityKind.Action, null, null,
            execution.Id, execution.Kind, execution.State, execution.FailureCode, canRetry, execution.Version, last,
            recipients, context.Documents[execution.Id].FirstOrDefault()?.Id, roleName);
    }

    private async Task<FormWorkflowRecipientResponse> DescribeRecipientAsync(FormActionRecipient recipient, FormActionExecution execution,
        WorkflowContext context, CancellationToken ct)
    {
        var delivery = recipient.OutboxMessageId is { } id ? context.Deliveries.GetValueOrDefault(id) : null;
        delivery ??= new FormActionRecipientDeliveryRow(recipient.State, recipient.FailureCode, null);
        var name = recipient.Kind switch
        {
            FormActionRecipientKind.Member when recipient.UserId is { } user => context.Names.Accounts.GetValueOrDefault(user),
            FormActionRecipientKind.Contact when recipient.ContactId is { } contact => context.Names.Contacts.GetValueOrDefault(contact),
            _ => null,
        };
        var address = recipient.Kind == FormActionRecipientKind.Address && recipient.Address is { } protectedAddress
            ? protector.TryUnprotect(protectedAddress) : null;
        var review = recipient.Channel == FormActionRecipientChannel.WhatsApp && delivery.ReviewedAtUtc is { } atUtc
            ? new FormExecutionReviewResponse(Actor(context, delivery.ReviewedBy), atUtc) : null;
        return new FormWorkflowRecipientResponse(recipient.Id, recipient.ExecutionId, recipient.Kind, recipient.Channel, name, address,
            delivery.State, delivery.FailureCode, review, context.CanRetry && await retry.CanRetryRecipientAsync(recipient, delivery, execution, ct), recipient.Version);
    }

    private static void AddDecisions(FormRecordWorkflowRow row, FormWorkflowApprovalResponse? approval, WorkflowContext context,
        List<FormWorkflowActivityResponse> activity)
    {
        var record = row.Record;
        if (approval?.DecidedBy is { } decision)
            activity.Add(History(FormWorkflowMoment.Approval, FormWorkflowActivityKind.Decision,
                decision.AtUtc, decision.Name, approval.Reason, approval.RoleName));
        if (record.CorrectedAtUtc is { } correctedAt)
            activity.Add(History(FormWorkflowMoment.Corrected, FormWorkflowActivityKind.Correction,
                correctedAt, Actor(context, record.CorrectedByUserId), record.CorrectionReason));
        if (record.VoidedAtUtc is { } voidedAt)
            activity.Add(History(FormWorkflowMoment.Voided, FormWorkflowActivityKind.Void,
                voidedAt, Actor(context, record.VoidedByUserId), record.VoidReason));
    }

    private static FormWorkflowActivityResponse History(FormWorkflowMoment moment, FormWorkflowActivityKind kind,
        DateTime atUtc, string actor, string? reason, string? roleName = null) =>
        new(moment, atUtc, kind, actor, reason, null, null, null, null, false, null, null, [], null, roleName);

    private static IEnumerable<(FormRespondentKind Kind, Guid? Id)> NamesToRead(FormRecordWorkflowRow row,
        IReadOnlyDictionary<Guid, FormActionRecipientDeliveryRow> deliveries, IReadOnlyList<FormWorkflowDeliveryEventRow> events)
    {
        var accounts = row.Executions.Select(action => action.LastRequestedByUserId)
            .Concat(deliveries.Values.Select(delivery => delivery.ReviewedBy))
            .Concat(events.Select(item => item.ActorUserId))
            .Concat([row.Approval?.DecidedByUserId, row.Record.CorrectedByUserId, row.Record.VoidedByUserId])
            .Concat(row.Recipients.Select(recipient => recipient.UserId));
        return accounts.Select(id => (FormRespondentKind.Member, id))
            .Concat(row.Recipients.Select(recipient => (FormRespondentKind.Contact, recipient.ContactId)));
    }

    private static FormWorkflowMoment MomentOf(FormRuleEvent @event) => @event switch
    {
        FormRuleEvent.Approved => FormWorkflowMoment.Approved,
        FormRuleEvent.Rejected => FormWorkflowMoment.Rejected,
        _ => FormWorkflowMoment.Received,
    };

    private static Guid? RoleId(FormRuleAction action) => action.RoleId ?? action.EmailRecipient?.RoleId;
    private static string UnknownName() => FormsTexts.Get("RecordExport.Respondent.Unknown");
    private static string Actor(WorkflowContext context, Guid? id) =>
        (id is { } user ? context.Names.Accounts.GetValueOrDefault(user) : null) ?? UnknownName();

    private sealed record WorkflowContext(IReadOnlyDictionary<Guid, string> RoleNames, FormRecordRespondentNames Names,
        IReadOnlyDictionary<Guid, FormActionRecipientDeliveryRow> Deliveries, ILookup<Guid, FormActionRecipient> Recipients,
        ILookup<Guid, FormRecordDocument> Documents, bool CanRetry);
}
