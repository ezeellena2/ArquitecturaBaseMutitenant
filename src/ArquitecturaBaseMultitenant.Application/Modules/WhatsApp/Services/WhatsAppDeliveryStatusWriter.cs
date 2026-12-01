using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Lo que Meta informa de un envío (entregado, leído o fallido) en el mensaje del chat y en el destinatario de la difusión que
/// salieron por ese mensaje de la cola; el motivo de un <c>status: failed</c> (B5) lleva el mismo código que un rechazo al enviar
/// (<see cref="WhatsAppSendFailures"/>). Lo del número de Plataforma se anota en la transacción del webhook; lo de una
/// organización lo deja el webhook en la cola durable de la entrada y se anota acá, dentro de su alcance, con los reintentos de
/// esa cola.
/// </summary>
internal sealed class WhatsAppDeliveryStatusWriter(IWhatsAppChatRepository chats, IPlatformWhatsAppChatRepository platformChats,
    IWhatsAppBroadcastRepository broadcasts, TimeProvider clock)
{
    internal async Task RecordPlatformStatusAsync(Guid outboxMessageId, WhatsAppMessageStatus status, string? wamid, string? failureReason,
        CancellationToken ct)
    {
        if (await platformChats.GetOutboundAsync(outboxMessageId, ct) is { } message)
            message.ConsolidateOutbox(WhatsAppDeliveryStatusPolicy.ToChatStatus(status), wamid, failureReason);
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
            message.ApplyDelivery(WhatsAppDeliveryStatusPolicy.ToChatStatus(resolvedStatus), statusEvent.Wamid, reason);
        if (await broadcasts.GetByOutboxMessageAsync(outboxMessageId, ct) is not { } recipient) return;
        if (resolvedStatus == WhatsAppMessageStatus.Failed) recipient.ApplyDeliveryFailure(reason!, occurredAtUtc);
        else recipient.ApplyDelivery(WhatsAppDeliveryStatusPolicy.ToRecipientStatus(resolvedStatus), occurredAtUtc);
    }
}
