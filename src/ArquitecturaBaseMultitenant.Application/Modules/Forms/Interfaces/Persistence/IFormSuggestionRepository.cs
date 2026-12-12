using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormSuggestionRepository
{
    Task LockGraphAsync(CancellationToken ct);
    Task<bool> ExistsCycleAsync(Guid sourceId, IReadOnlyCollection<Guid> destinations, CancellationToken ct);
    Task<int> CountIncomingAsync(Guid formId, FormAudience audience, CancellationToken ct);
    Task<FormSuggestionSet?> FindCurrentAsync(Guid formId, CancellationToken ct);
    Task<FormSuggestionSet?> FindRevisionAsync(Guid formId, int revision, CancellationToken ct);
    Task<PagedResult<FormSuggestionRevisionRow>> ListRevisionsAsync(Guid formId, PagedRequest page, CancellationToken ct);
    Task<IReadOnlyList<FormSuggestionFormRow>> ListDestinationsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListMatchingAsync(Guid recordId, IReadOnlyDictionary<Guid, IReadOnlyList<FormRecordConditionFilter>> suggestions, CancellationToken ct);
    Task<PagedResult<FormSuggestionDestinationResponse>> ListCompatibleAsync(Guid sourceId, FormAudience audience, PagedRequest page, CancellationToken ct);
    void Add(FormSuggestionSet set, IReadOnlyList<FormSuggestion> suggestions);
}
