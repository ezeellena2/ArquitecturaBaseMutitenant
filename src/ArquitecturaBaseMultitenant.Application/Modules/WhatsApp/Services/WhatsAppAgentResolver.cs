using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>El equipo pertenece a WhatsApp. El puerto de asistentes solo recibe el identificador elegido.</summary>
internal sealed class WhatsAppAgentResolver(IWhatsAppTeamReader teams, IConversationAgentReader agents)
{
    internal async Task<Guid?> ChooseAsync(WhatsAppChat chat, CancellationToken ct)
    {
        if (chat.TeamId is { } teamId &&
            await teams.FindOrganizationAsync(teamId, ct) is { AssistantId: { } agentId } team && team.Inbox == chat.Inbox)
        {
            var assigned = await agents.ReadIdentitiesAsync([agentId], ct);
            if (assigned is [{ IsActive: true } identity] && identity.Id == agentId) return agentId;
        }

        return null;
    }

    internal Task<Result<ConversationAgentConfig>> ReadStartedAsync(Guid? agentId, CancellationToken ct) =>
        agents.GetRuntimeAsync(agentId, ct);
}
