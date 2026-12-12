using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormSuggestionService
{
    Task<Result<FormSuggestionsResponse>> GetAsync(Guid formId, CancellationToken ct);
    Task<Result<FormSuggestionsUpdatedResponse>> SaveAsync(Guid formId, int revision, IReadOnlyList<FormSuggestion>? suggestions, CancellationToken ct);
    Task<Result<PagedResult<FormSuggestionRevisionResponse>>> ListRevisionsAsync(Guid formId, FormSuggestionPageRequest page, CancellationToken ct);
    Task<Result<FormSuggestionsResponse>> GetRevisionAsync(Guid formId, int revision, CancellationToken ct);
    Task<Result<PagedResult<FormSuggestionDestinationResponse>>> ListDestinationsAsync(Guid formId, FormSuggestionPageRequest page, CancellationToken ct);
    Task<Result<FormSuggestionQuestionsResponse>> ListDestinationQuestionsAsync(Guid formId, Guid destinationId, CancellationToken ct);
    Task<Result<PagedResult<FormRuleQuestionOptionResponse>>> ListQuestionOptionsAsync(Guid formId, Guid fieldId, FormSuggestionPageRequest page,
        CancellationToken ct);
}
