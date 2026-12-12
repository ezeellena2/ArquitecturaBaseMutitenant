namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

public sealed record ConversationAgentActionTargetRow(Guid Id, string Name, bool IsPrimary, bool IsActive);
