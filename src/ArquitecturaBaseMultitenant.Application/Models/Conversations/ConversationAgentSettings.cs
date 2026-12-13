using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;

namespace ArquitecturaBaseMultitenant.Application.Models.Conversations;

public enum ConversationActionKind { OfferForm, ExactReply, AnswerFromKnowledge, AskButtons, Handoff, Ignore, ProposeAuthoring }
public enum ConversationCaseAudience { Customers, Internal, Both }
public enum ConversationInputKind { Any, Text, Audio, Document }
public enum ConversationBusinessDayState { Unknown, Open, Closed, AllDay }
public enum ConversationBusinessLocationKind { Unknown, Physical, Area }

public sealed record ConversationAgentProfile(string Name, string Presentation, string Tone, string Scope,
    string Boundaries, string UnknownResponse, string HandoffMessage)
{
    public override string ToString() => nameof(ConversationAgentProfile);
}

public sealed record ConversationAgentCase(Guid Id, string Name, string When, ConversationCaseAudience Audience,
    ConversationInputKind Input, ConversationCaseAction Action, int Position, bool Active)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? IsFallback { get; init; }

    public override string ToString() => nameof(ConversationAgentCase);
}

public sealed record ConversationCaseAction(ConversationActionKind Kind, Guid? FormId, string? Text,
    IReadOnlyList<ConversationCaseButton>? Buttons)
{
    public override string ToString() => nameof(ConversationCaseAction);
}

public sealed record ConversationCaseButton(string Id, string Text)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? FormId { get; init; }

    public override string ToString() => nameof(ConversationCaseButton);
}

public sealed record ConversationAgentInboxLimits(int MaxReplyLength, int RepliesPerDay, int FormOffersPerDay,
    int? ReofferDeclinedAfterDays)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RestrictedTopics { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ForbiddenPromises { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<ConversationActionKind>? AllowedActions { get; init; }

    public override string ToString() => nameof(ConversationAgentInboxLimits);
}

public sealed record ConversationAgentLimits(ConversationAgentInboxLimits Customers, ConversationAgentInboxLimits Internal);

public sealed record ConversationAgentMaximums(int MaxReplyLength, int MaxRepliesPerDay, int MaxFormOffersPerDay);

public sealed record ConversationAgentKnowledge(ConversationKnowledgeBusiness Business, ConversationKnowledgeLocation Location,
    ConversationKnowledgeHours Hours, string? Products, string? Policies, IReadOnlyList<ConversationKnowledgeFaq> Faq)
{
    public override string ToString() => nameof(ConversationAgentKnowledge);
}

public sealed record ConversationKnowledgeBusiness(string Name, string Description);

public sealed record ConversationKnowledgeLocation(ConversationBusinessLocationKind Kind, string? Address, string? Reference, string? Area)
{
    public override string ToString() => nameof(ConversationKnowledgeLocation);
}

public sealed record ConversationKnowledgeHours(IReadOnlyList<ConversationKnowledgeDay> Days,
    IReadOnlyList<ConversationKnowledgeSpecialDate> SpecialDates);

public sealed record ConversationKnowledgeDay(ConversationBusinessDayState State, IReadOnlyList<ConversationKnowledgeSlot> Slots);

public sealed record ConversationKnowledgeSpecialDate(DateOnly Date, ConversationBusinessDayState State,
    IReadOnlyList<ConversationKnowledgeSlot> Slots);

public sealed record ConversationKnowledgeSlot(string From, string To, bool NextDay);

public sealed record ConversationKnowledgeFaq(Guid Id, string Question, string Answer)
{
    public override string ToString() => nameof(ConversationKnowledgeFaq);
}

public sealed record ConversationAgentResponse(ConversationAgentProfile? Profile, IReadOnlyList<ConversationAgentCase> Cases,
    ConversationAgentLimits Limits, uint Version, ConversationAgentKnowledge? Knowledge, uint? KnowledgeVersion,
    ConversationQuotaResponse? ConversationQuota)
{
    public ConversationAgentMaximums? Maximums { get; init; }
}

public sealed record ConversationAgentSavedResponse(uint Version, uint KnowledgeVersion);

public sealed record ConversationAgentTestResponse(IReadOnlyList<ConversationAgentTestAction> Actions);

public sealed record ConversationAgentTestAction(Guid? CaseId, string? Why,
    IReadOnlyList<ConversationAgentUsedField>? Used, ConversationAgentPreview Preview)
{
    public override string ToString() => nameof(ConversationAgentTestAction);
}

public sealed record ConversationAgentUsedField(Guid FormId, Guid? FieldId, string Label);

public sealed record ConversationAgentPreview(ConversationActionKind Kind, string? Text,
    IReadOnlyList<ConversationCaseButton>? Buttons, ConversationOfferedFormPreview? Form)
{
    public override string ToString() => nameof(ConversationAgentPreview);
}

public sealed record ConversationOfferedFormPreview(Guid Id, string Name, IReadOnlyList<ConversationPrefillPreview>? Prefill);

public sealed record ConversationPrefillPreview(Guid FieldId, string Label, JsonElement Value)
{
    public override string ToString() => nameof(ConversationPrefillPreview);
}
