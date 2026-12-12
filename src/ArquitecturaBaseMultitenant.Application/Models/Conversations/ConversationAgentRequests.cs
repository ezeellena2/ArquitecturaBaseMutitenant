using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

public sealed record ConversationAgentConfig(ConversationAgentProfile? Profile, IReadOnlyList<ConversationAgentCase> Cases,
    ConversationAgentLimits Limits, uint Version, ConversationAgentKnowledge? Knowledge, uint? KnowledgeVersion)
{
    public ConversationAgentMaximums? Maximums { get; init; }
    public ConversationQuotaResponse? ConversationQuota { get; init; }
    public ConversationAgentIdentity? Identity { get; init; }
    public override string ToString() => nameof(ConversationAgentConfig);
}

public sealed record ConversationAgentVersions(uint Version, uint KnowledgeVersion);

public sealed record ConversationAgentTest(IReadOnlyList<string> Messages, StructuredConversationInbox Inbox)
{
    public override string ToString() => nameof(ConversationAgentTest);
}

public sealed record ConversationAgentTestResult(IReadOnlyList<ConversationAgentTestAction> Actions)
{
    public override string ToString() => nameof(ConversationAgentTestResult);
}
