using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IConversationTopicStore<TTopic> where TTopic : ConversationTopic
{
    Task<PagedResult<TTopic>> ListAsync(ConversationTopicListRequest request, CancellationToken ct);
    Task<UnansweredTopicFilterCountsResponse> CountAsync(string? search, CancellationToken ct);
    Task<TTopic?> GetForUpdateAsync(Guid id, CancellationToken ct);
    Task LockReviewerAsync(Guid reviewerId, CancellationToken ct);
    Task ClearReviewerAsync(Guid reviewerId, CancellationToken ct);
    Task<TTopic?> LockForQuestionAsync(string key, CancellationToken ct);
    Task<bool> TryAddReporterAsync(Guid topicId, Guid sender, CancellationToken ct);
    Task<IReadOnlyList<string>> ListReviewedAsync(int limit, CancellationToken ct);
    void Add(TTopic topic);
}
