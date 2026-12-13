using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Solo un menú en condiciones de llegar puede dejar el chat a la espera de un equipo. Una opción elegida después de que
/// dejó de esperar (ya la contesta el principal) todavía pasa a ese equipo mientras el chat no tenga uno. La opción del menú
/// que el chat espera pasa a su equipo aunque mientras tanto hayan dado de baja a los demás asistentes.
/// </summary>
internal sealed class WhatsAppAssistantMenuGuard(IConversationAgentReader agents, IWhatsAppChatRepository chats, TimeProvider clock)
{
    internal async Task<bool> CanRouteAsync(WhatsAppChat chat, bool startsWithBot, DateTime inboundAtUtc, CancellationToken ct,
        bool choosesOption = false)
    {
        if (chat.Inbox != WhatsAppInbox.Customers || chat.LastInboundAtUtc != inboundAtUtc) return false;
        if (startsWithBot) chat.CompleteAssistantTeamMenu();
        if (!startsWithBot && chat.AssistantTeamMenuOutboxId is null && !(choosesOption && chat.TeamId is null)) return false;
        // La persona ya eligió del menú que se le mostró: su elección vale aunque ya no queden varios asistentes activos.
        if (!startsWithBot && choosesOption && chat.AssistantTeamMenuOutboxId is not null && !chat.IsAttended) return true;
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
