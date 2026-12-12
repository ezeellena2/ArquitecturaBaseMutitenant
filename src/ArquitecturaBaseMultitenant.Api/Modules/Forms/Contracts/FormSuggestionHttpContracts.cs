using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

public sealed record FormSuggestionsHttpRequest(int Revision, IReadOnlyList<FormSuggestion>? Suggestions);

public sealed record FormSuggestionPageHttpQuery(int? Page, int? PageSize, string? Search);

public sealed record FormRuleProposalHttpRequest(string? Text)
{
    public override string ToString() => nameof(FormRuleProposalHttpRequest);
}
