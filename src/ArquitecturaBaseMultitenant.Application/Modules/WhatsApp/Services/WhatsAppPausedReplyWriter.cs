using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Devuelve a las personas el chat cuya respuesta automática no llegó a salir por un corte técnico o un mantenimiento (B13). No asigna a
/// nadie ni manda nada: el chat vuelve a esperar en su equipo.
/// </summary>
internal sealed class WhatsAppPausedReplyWriter(IWhatsAppMessageRepository messages, IWhatsAppChatRepository chats,
    WhatsAppWaitingNoticeTriggerIssuer waitingNotices, TimeProvider clock)
{
    /// <summary>Con la respuesta ya cerrada en la cola. Repetirlo no cambia nada.</summary>
    internal async Task RestoreAsync(WhatsAppChatMessage outbound, Guid outboxMessageId, CancellationToken ct)
    {
        if (outbound.AuthorUserId is not null || await chats.GetLastInboundAsync(outbound.ChatId, ct) is not { } inbound
            || !await messages.ExpiredAfterPauseAsync(outboxMessageId, inbound.Wamid, ct)
            || await chats.GetByIdForUpdateAsync(outbound.ChatId, ct) is not { } chat) return;
        var previousWaitingSinceUtc = chat.WaitingSinceUtc;
        if (chat.RestorePausedReply(inbound.Id, outboxMessageId, clock.GetUtcNow().UtcDateTime))
            await waitingNotices.PublishChangeAsync(chat, chat.TeamId, previousWaitingSinceUtc, ct);
    }
}
