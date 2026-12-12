using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record WhatsAppAssistantActionResponse(string? CaseName, ConversationActionKind Kind, string? Why,
    IReadOnlyList<ConversationAgentUsedField> Used, string? Text, DateTime CreatedAtUtc)
{
    public override string ToString() => nameof(WhatsAppAssistantActionResponse);
}
