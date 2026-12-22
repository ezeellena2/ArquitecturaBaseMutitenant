using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

/// <summary>Una entrega de la tanda. La dirección y el contenido quedan solo en el correo cifrado.</summary>
public sealed class AssistantBudgetDelivery : Entity
{
    private AssistantBudgetDelivery() { }
    public Guid AlertId { get; private set; }
    public Guid MessageId { get; private set; }
    public Guid? UserId { get; private set; }
    public string DestinationKey { get; private set; } = null!;
    public OutboxStatus? FinalStatus { get; private set; }

    public static AssistantBudgetDelivery Create(Guid alertId, Guid messageId, Guid? userId, string destinationKey) =>
        new() { AlertId = alertId, MessageId = messageId, UserId = userId, DestinationKey = destinationKey };

    public void Settle(OutboxStatus status)
    {
        if (status != OutboxStatus.Pending) FinalStatus = status;
    }
}
