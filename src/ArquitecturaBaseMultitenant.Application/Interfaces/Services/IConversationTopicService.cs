using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

public interface IConversationTopicService
{
    Task<Result<PagedResult<UnansweredTopicResponse>>> ListAsync(ConversationTopicListRequest request, CancellationToken ct);
    Task<Result<UnansweredTopicFilterCountsResponse>> CountAsync(string? search, CancellationToken ct);
    Task<Result<VersionResponse>> ReviewAsync(Guid id, uint version, CancellationToken ct);
    Task<Result<VersionResponse>> DismissAsync(Guid id, uint version, CancellationToken ct);
}
