using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;

public sealed record SaveWhatsAppAgentHttpRequest(ConversationAgentProfile? Profile, IReadOnlyList<ConversationAgentCase>? Cases,
    ConversationAgentLimits Limits, uint Version, ConversationAgentKnowledge? Knowledge, uint? KnowledgeVersion)
{
    public override string ToString() => nameof(SaveWhatsAppAgentHttpRequest);
}

public sealed record TestWhatsAppAgentHttpRequest(IReadOnlyList<string>? Messages, WhatsAppInbox Inbox)
{
    public override string ToString() => nameof(TestWhatsAppAgentHttpRequest);
}

public sealed record WhatsAppInboxAttentionResponse(WhatsAppAttentionMode Mode, WhatsAppAttentionReturnRule ReturnRule,
    int? IdleMinutes, uint Version);

public sealed record WhatsAppAttentionResponse(WhatsAppInboxAttentionResponse Customers, WhatsAppInboxAttentionResponse Internal);

public sealed record UpdateWhatsAppPinHttpRequest(bool Pinned, uint Version);

public sealed record ConversationVersionHttpRequest(uint Version);

public sealed record SendWhatsAppSuggestionHttpRequest(IReadOnlyList<Guid>? FieldIds);

public sealed record WhatsAppAssistantActionResponse(string? CaseName, ConversationActionKind Kind,
    string? Why, IReadOnlyList<ConversationAgentUsedField> Used, string? Text, DateTime CreatedAtUtc)
{
    public override string ToString() => nameof(WhatsAppAssistantActionResponse);
}
