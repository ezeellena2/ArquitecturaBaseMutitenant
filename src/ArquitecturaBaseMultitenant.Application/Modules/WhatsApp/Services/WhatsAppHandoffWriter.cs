using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal readonly record struct WhatsAppAssistantOutgoingReceipt(Guid MessageId, Guid OutboxMessageId);

/// <summary>
/// El asistente deriva el chat a una persona: cambia el modo, avisa a la otra parte si puede y, con un equipo, empieza la espera que
/// cuenta «Chats esperando». Con <c>tracked</c>, el texto vuelve a pasar por el control del asistente antes de salir.
/// </summary>
internal sealed class WhatsAppHandoffWriter(IWhatsAppChatRepository chats, WhatsAppReplyIssuer replies, WhatsAppConversationMessageWriter messages,
    WhatsAppWaitingNoticeTriggerIssuer waitingNotices, TimeProvider clock)
{
    internal async Task<WhatsAppAssistantOutgoingReceipt?> WriteAsync(WhatsAppChat chat, WhatsAppNeedsPersonReason reason, string? text, DateTime nowUtc,
        CancellationToken ct, int? replyLimit = null, bool tracked = false)
    {
        if (chat.HandoffAttention(reason, nowUtc, replyLimit) is not { } changed) return null;
        chats.Add(changed);
        // Lo atendía el asistente: hasta acá no esperaba a una persona.
        await waitingNotices.ScheduleForChangeAsync(platform: false, chat, chat.TeamId, previousWaitingSinceUtc: null, ct);
        if (string.IsNullOrWhiteSpace(text) || !chat.IsWindowOpen(nowUtc) ||
            await replies.PrepareAssistantAsync(chat, ct) is not { IsSuccess: true } prepared)
        {
            await messages.NoticeAsync(chat, ct);
            return null;
        }

        var outboxId = replies.IssueAssistant(chat, prepared.Value, text, buttons: null, tracked);
        var message = await messages.AddOutboundAsync(chat, WhatsAppChatMessageKind.Text, null, null, text, outboxId, null, nowUtc, ct);
        return new WhatsAppAssistantOutgoingReceipt(message.Id, outboxId);
    }

    /// <summary>
    /// La ráfaga se atendió recién con la ventana cerrada (B13): el asistente ya no puede contestarla y el chat espera a una persona, sin
    /// pase ni cambio de modo.
    /// </summary>
    internal async Task RestoreExpiredAsync(WhatsAppChat chat, Guid inboundId, CancellationToken ct)
    {
        var previousWaitingSinceUtc = chat.WaitingSinceUtc;
        if (chat.RestoreExpiredInbound(inboundId, clock.GetUtcNow().UtcDateTime))
            await waitingNotices.PublishChangeAsync(chat, chat.TeamId, previousWaitingSinceUtc, ct);
    }
}
