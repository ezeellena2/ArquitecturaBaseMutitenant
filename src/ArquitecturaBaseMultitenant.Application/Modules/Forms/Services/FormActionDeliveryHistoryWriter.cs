using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormActionDeliveryHistoryWriter(IFormActionDeliveryEventRepository events, IFormActionRepository executions)
{
    internal async Task RecordRetryAsync(FormActionExecution execution, Guid? recipientId, Guid actorUserId, DateTime atUtc,
        CancellationToken ct)
    {
        if (execution.LastRequestKind is { } previousKind && execution.LastRequestedByUserId is { } previousActor
            && execution.LastRequestedAtUtc is { } previousAt)
        {
            var previous = FormActionDeliveryEvent.Retry(execution, recipientId: null, previousKind, previousActor, previousAt);
            if (!await events.ContainsRetryAsync(previous, ct)) events.Add(previous);
        }

        var kind = recipientId.HasValue ? FormExecutionLastRequestKind.RetryRecipient : FormExecutionLastRequestKind.Retry;
        events.Add(FormActionDeliveryEvent.Retry(execution, recipientId, kind, actorUserId, atUtc));
    }

    internal async Task RecordReviewAsync(FormActionRecipient recipient, FormActionRecipientDeliveryRow delivery, CancellationToken ct)
    {
        if (delivery.ReviewedAtUtc is not { } atUtc || recipient.OutboxMessageId is not { } messageId
            || await events.ExistsAsync(messageId, ct) || await executions.FindAsync(recipient.ExecutionId, ct) is not { } execution)
            return;

        events.Add(FormActionDeliveryEvent.Review(execution, recipient.Id, messageId, delivery.ReviewedBy, atUtc));
    }
}
