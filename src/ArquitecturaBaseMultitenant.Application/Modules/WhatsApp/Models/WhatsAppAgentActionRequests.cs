using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record CreateAgentActionRequest(string Name);
public sealed record SaveAgentActionRequest(Guid Id, ConversationAgentConfig Configuration);
public sealed record DeactivateAgentActionRequest(Guid Id, uint Version);
public sealed record AssignTeamAgentActionRequest(Guid Id, Guid? AssistantId, uint Version);
