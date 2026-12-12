using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Common;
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

    internal async Task<Result<ConversationAgentConfig>> ReadForBurstAsync(Guid? agentId, CancellationToken ct)
    {
        var selected = await ReadStartedAsync(agentId, ct);
        return agentId is not null && selected.IsFailure && selected.Error.Code == ConversationAgentErrors.NotFoundCode
            ? await ReadStartedAsync(null, ct) : selected;
    }

    internal Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct) => agents.LockActiveAsync(agentId, ct);
}
