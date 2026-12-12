using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

public sealed record WhatsAppAgentListItemResponse(Guid Id, string Name, bool IsPrimary, bool IsActive,
    int TeamCount, IReadOnlyList<WhatsAppReferenceResponse> Teams);

public sealed record WhatsAppAgentFilterCountsResponse(int All, int Active, int Inactive);

public sealed record WhatsAppAgentDetailResponse(Guid Id, string Name, bool IsPrimary, bool IsActive,
    ConversationAgentProfile? Profile, IReadOnlyList<ConversationAgentCase> Cases, ConversationAgentLimits Limits,
    uint Version, ConversationAgentKnowledge? Knowledge, uint? KnowledgeVersion, ConversationQuotaResponse? ConversationQuota)
{
    public ConversationAgentMaximums? Maximums { get; init; }
}
