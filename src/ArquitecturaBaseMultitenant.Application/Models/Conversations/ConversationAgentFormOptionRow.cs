using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

public sealed record ConversationAgentFormOptionRow(Guid Id, string Name, StructuredFormAudience Audience);
