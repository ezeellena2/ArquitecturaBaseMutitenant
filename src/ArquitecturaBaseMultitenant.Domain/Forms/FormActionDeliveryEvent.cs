using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public enum FormActionDeliveryEventKind { Retry, RetryRecipient, Review }

/// <summary>Autoría de un reintento o revisión, independiente del envío vigente y de la retención de la cola.</summary>
public sealed class FormActionDeliveryEvent : Entity, ITenantOwned, IGrowsWithoutBound
{
    private FormActionDeliveryEvent() { }
    private FormActionDeliveryEvent(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }
    public Guid RecordId { get; private set; }
    public Guid ExecutionId { get; private set; }
    public Guid? RecipientId { get; private set; }
    public Guid? ActorUserId { get; private set; }
    public DateTime AtUtc { get; private set; }
    public FormActionDeliveryEventKind Kind { get; private set; }

    public static FormActionDeliveryEvent Retry(FormActionExecution execution, Guid? recipientId,
        FormExecutionLastRequestKind kind, Guid actorUserId, DateTime atUtc) => new()
        {
            RecordId = execution.RecordId,
            ExecutionId = execution.Id,
            RecipientId = recipientId,
            ActorUserId = actorUserId,
            AtUtc = atUtc,
            Kind = kind == FormExecutionLastRequestKind.Retry ? FormActionDeliveryEventKind.Retry : FormActionDeliveryEventKind.RetryRecipient,
        };

    public static FormActionDeliveryEvent Review(FormActionExecution execution, Guid recipientId,
        Guid messageId, Guid? actorUserId, DateTime atUtc) => new(messageId)
        {
            RecordId = execution.RecordId,
            ExecutionId = execution.Id,
            RecipientId = recipientId,
            ActorUserId = actorUserId,
            AtUtc = atUtc,
            Kind = FormActionDeliveryEventKind.Review,
        };
}
