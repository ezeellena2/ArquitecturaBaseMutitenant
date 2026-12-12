using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public enum FormSuggestionMode { Assistant, Always }

public sealed record FormSuggestion(Guid Id, Guid DestinationId, FormSuggestionMode Mode, IReadOnlyList<FormRuleCondition> Conditions,
    IReadOnlyList<FormSuggestionMapping> Mappings);

public sealed record FormSuggestionMapping(Guid FromFieldId, Guid ToFieldId);

public enum FormSuggestionDestinationState { Available, Deactivated, AppOnly, Unavailable }

public sealed record FormSuggestionDestinationResponse(Guid Id, string Name);

public sealed record FormSuggestionQuestionResponse(Guid Id, string Label, FormQuestionType Type)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<Guid>? SourceQuestionIds { get; init; }
}

public sealed record FormSuggestionQuestionsResponse(IReadOnlyList<FormSuggestionQuestionResponse> Questions);

public sealed record FormSuggestionSourceResponse(string Name, bool AppOnly, IReadOnlyList<FormRuleQuestionResponse> Questions,
    IReadOnlyList<FormRuleSelectedQuestionOptionResponse> SelectedOptions)
{
    public bool HasPublishedVersion { get; init; }
}

public sealed record FormSuggestionSelectionResponse(Guid Id, string Name, FormSuggestionDestinationState State,
    IReadOnlyList<FormSuggestionQuestionResponse> SelectedQuestions);

public sealed record FormSuggestionsResponse(int Revision, IReadOnlyList<FormSuggestion> Suggestions,
    FormSuggestionSourceResponse Source, IReadOnlyList<FormSuggestionSelectionResponse> SelectedDestinations);

public sealed record FormSuggestionRevisionResponse(int Revision, string SavedBy, DateTime SavedAtUtc);

public sealed record FormSuggestionsUpdatedResponse(int Revision);

public sealed record FormRuleProposalResponse(FormRule Rule);
