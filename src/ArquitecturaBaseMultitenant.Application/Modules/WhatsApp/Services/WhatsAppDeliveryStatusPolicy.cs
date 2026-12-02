using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Qué estado del chat, del destinatario de una difusión y del evento encolado corresponde a lo que informa Meta.</summary>
internal static class WhatsAppDeliveryStatusPolicy
{
    internal static WhatsAppChatMessageStatus ToChatStatus(WhatsAppMessageStatus status) => status switch
    {
        WhatsAppMessageStatus.Read => WhatsAppChatMessageStatus.Read,
        WhatsAppMessageStatus.Delivered => WhatsAppChatMessageStatus.Delivered,
        WhatsAppMessageStatus.Failed => WhatsAppChatMessageStatus.Failed,
        WhatsAppMessageStatus.Sent => WhatsAppChatMessageStatus.Sent,
        _ => WhatsAppChatMessageStatus.Pending,
    };

    internal static WhatsAppRecipientStatus ToRecipientStatus(WhatsAppMessageStatus status) => status switch
    {
        WhatsAppMessageStatus.Read => WhatsAppRecipientStatus.Read,
        WhatsAppMessageStatus.Delivered => WhatsAppRecipientStatus.Delivered,
        WhatsAppMessageStatus.Failed => WhatsAppRecipientStatus.Failed,
        _ => WhatsAppRecipientStatus.Sent,
    };

    internal static string ToQueuedEventType(WhatsAppMessageStatus status) => status switch
    {
        WhatsAppMessageStatus.Delivered => WhatsAppMessage.DeliveryDeliveredEventType,
        WhatsAppMessageStatus.Read => WhatsAppMessage.DeliveryReadEventType,
        WhatsAppMessageStatus.Failed => WhatsAppMessage.DeliveryFailureEventType,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unsupported queued delivery status."),
    };
}
