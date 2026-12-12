using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record WhatsAppAssistantActionResponse(string? CaseName, ConversationActionKind Kind, string? Why,
    IReadOnlyList<ConversationAgentUsedField> Used, string? Text, DateTime CreatedAtUtc)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AssistantName { get; init; }

    public override string ToString() => nameof(WhatsAppAssistantActionResponse);
}
