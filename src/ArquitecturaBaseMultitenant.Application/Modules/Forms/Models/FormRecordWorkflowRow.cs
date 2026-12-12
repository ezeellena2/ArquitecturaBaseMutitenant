using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormRecordWorkflowRow(FormRecord Record, FormApprovalTask? Approval, IReadOnlyList<FormActionExecution> Executions,
    IReadOnlyList<FormActionRecipient> Recipients, IReadOnlyList<FormRecordDocument> Documents)
{
    public override string ToString() => nameof(FormRecordWorkflowRow);
}

public sealed record FormWorkflowDeliveryEventRow(Guid Id, FormActionDeliveryEventKind Kind, Guid ExecutionId, Guid? RecipientId,
    Guid? ActorUserId, DateTime AtUtc, FormRuleEvent Event);
