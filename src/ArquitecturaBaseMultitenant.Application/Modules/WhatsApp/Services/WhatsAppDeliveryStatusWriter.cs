using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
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
internal sealed class WhatsAppDeliveryStatusWriter(IWhatsAppMessageRepository messages, IWhatsAppChatRepository chats,
    IPlatformWhatsAppChatRepository platformChats, IWhatsAppBroadcastRepository broadcasts, WhatsAppLiveNoticeIssuer liveNotices,
    ITenantContext tenant, TimeProvider clock, WhatsAppFormActionSettlementWriter formNotices, WhatsAppAssistantSettlementWriter assistant)
{
    internal async Task RecordPlatformStatusAsync(Guid outboxMessageId, WhatsAppMessageStatus status, string? wamid, string? failureReason,
        CancellationToken ct, bool notify = true)
    {
        if (await platformChats.GetOutboundAsync(outboxMessageId, ct) is { } message
            && message.ConsolidateOutbox(WhatsAppDeliveryStatusPolicy.ToChatStatus(status), wamid, failureReason) && notify)
        {
            liveNotices.Platform(message.ChatId);
        }
    }

    internal async Task RecordSettlementAsync(Guid outboxMessageId, CancellationToken ct)
    {
        if (tenant.TenantId is null)
        {
            if (await platformChats.GetOutboundAsync(outboxMessageId, ct) is { } message)
                liveNotices.Platform(message.ChatId);
            return;
        }

        if (await chats.GetOutboundAsync(outboxMessageId, ct) is { } outbound)
        {
            await formNotices.ObserveOutboxAsync(outbound, ct);
            await liveNotices.OrganizationAsync([outbound.ChatId], ct);
            await assistant.RecordMenuAsync(outbound, ct);
            await assistant.RestorePausedAsync(outbound, outboxMessageId, ct);
        }
        await assistant.RecordAsync(outboxMessageId, expired: false, ct);
    }

    internal async Task RecordAssistantExpiryAsync(Guid outboxMessageId, CancellationToken ct)
    {
        if (tenant.TenantId is not null && await chats.GetOutboundAsync(outboxMessageId, ct) is { } outbound)
        {
            await assistant.RecordMenuAsync(outbound, ct);
            await assistant.RestorePausedAsync(outbound, outboxMessageId, ct);
        }
        await assistant.RecordAsync(outboxMessageId, expired: true, ct);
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
        // Entregado y leído del mismo mensaje son dos filas de la cola que dos copias pueden tomar a la vez: con el lock del mensaje
        // (el mismo del webhook) se anotan en serie, y un entregado que llega segundo ya no pisa el leído que lee.
        await messages.LockStreamAsync(statusEvent.PhoneNumberId, statusEvent.Wamid, ct);
        if (await chats.GetOutboundAsync(outboxMessageId, ct) is { } message
            && message.ApplyDelivery(WhatsAppDeliveryStatusPolicy.ToChatStatus(resolvedStatus), statusEvent.Wamid, reason))
        {
            await formNotices.ObserveChatAsync(message, ct);
            await liveNotices.OrganizationAsync([message.ChatId], ct);
        }
        // La respuesta y la baja no toman el lock del mensaje: el destinatario se lee con su fila bloqueada, así una que se
        // confirmó en el medio no queda debajo de la entrega (el dominio no la pisa) y una posterior espera a esta.
        if (await broadcasts.GetByOutboxMessageForUpdateAsync(outboxMessageId, ct) is not { } recipient) return;
        if (resolvedStatus == WhatsAppMessageStatus.Failed) recipient.ApplyDeliveryFailure(reason!, occurredAtUtc);
        else recipient.ApplyDelivery(WhatsAppDeliveryStatusPolicy.ToRecipientStatus(resolvedStatus), occurredAtUtc);
    }
}
