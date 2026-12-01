using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El motivo de un <c>status: failed</c> que informa Meta (B5), con el mismo código que un rechazo al enviar
/// (<see cref="WhatsAppSendFailures"/>): en el mensaje del chat y en el destinatario de la difusión que salieron por ese mensaje
/// de la cola. Lo del número de Plataforma se anota en la transacción del webhook; lo de una organización lo deja el webhook en
/// la cola durable de la entrada y se anota acá, dentro de su alcance, con los reintentos de esa cola.
/// </summary>
internal sealed class WhatsAppDeliveryFailureWriter(IWhatsAppChatRepository chats, IPlatformWhatsAppChatRepository platformChats,
    IWhatsAppBroadcastRepository broadcasts, TimeProvider clock)
{
    internal Task RecordPlatformAsync(Guid outboxMessageId, string wamid, string failureReason, CancellationToken ct) =>
        RecordPlatformStatusAsync(outboxMessageId, WhatsAppMessageStatus.Failed, wamid, failureReason, ct);

    internal async Task RecordPlatformStatusAsync(Guid outboxMessageId, WhatsAppMessageStatus status, string? wamid, string? failureReason,
        CancellationToken ct)
    {
        if (await platformChats.GetOutboundAsync(outboxMessageId, ct) is { } message)
            message.ConsolidateOutbox(WhatsAppDeliveryMapping.ToChatStatus(status), wamid, failureReason);
    }

    internal async Task RecordOrganizationAsync(WhatsAppMessage statusEvent, CancellationToken ct)
    {
        if (!statusEvent.IsDeliveryStatus || statusEvent.OutboxMessageId is not { } outboxMessageId) return;
        WhatsAppMessageStatus resolvedStatus;
        string? reason = null;
        switch (statusEvent.EventType)
        {
            case WhatsAppMessage.DeliveryFailureEventType:
                if (statusEvent.FailureReason is null) return;
                resolvedStatus = WhatsAppMessageStatus.Failed;
                reason = statusEvent.FailureReason;
                break;
            case WhatsAppMessage.DeliveryDeliveredEventType:
                resolvedStatus = WhatsAppMessageStatus.Delivered;
                break;
            case WhatsAppMessage.DeliveryReadEventType:
                resolvedStatus = WhatsAppMessageStatus.Read;
                break;
            default:
                return;
        }
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var occurredAtUtc = statusEvent.OccurredAtUtc > nowUtc ? nowUtc : statusEvent.OccurredAtUtc;
        if (await chats.GetOutboundAsync(outboxMessageId, ct) is { } message)
            message.ApplyDelivery(WhatsAppDeliveryMapping.ToChatStatus(resolvedStatus), statusEvent.Wamid, reason);
        if (await broadcasts.GetByOutboxMessageAsync(outboxMessageId, ct) is not { } recipient) return;
        if (resolvedStatus == WhatsAppMessageStatus.Failed) recipient.ApplyDeliveryFailure(reason!, occurredAtUtc);
        else recipient.ApplyDelivery(WhatsAppDeliveryMapping.ToRecipientStatus(resolvedStatus), occurredAtUtc);
    }
}
