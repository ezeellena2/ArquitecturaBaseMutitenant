using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Solo un menú en condiciones de llegar puede dejar el chat a la espera de un equipo.</summary>
internal sealed class WhatsAppAssistantMenuGuard(IConversationAgentReader agents, IWhatsAppChatRepository chats, TimeProvider clock)
{
    internal async Task<bool> CanRouteAsync(WhatsAppChat chat, bool startsWithBot, DateTime inboundAtUtc, CancellationToken ct)
    {
        if (chat.Inbox != WhatsAppInbox.Customers || chat.LastInboundAtUtc != inboundAtUtc) return false;
        if (startsWithBot) chat.CompleteAssistantTeamMenu();
        if (!startsWithBot && chat.AssistantTeamMenuOutboxId is null) return false;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (chat.IsAttended || !await agents.HasMultipleActiveAsync(ct) ||
            chat.AssistantTeamMenuOutboxId is { } menuId && !await chats.HasAvailableAssistantMenuAsync(menuId, nowUtc, ct))
        {
            chat.CompleteAssistantTeamMenu();
            return false;
        }

        return true;
    }
}
