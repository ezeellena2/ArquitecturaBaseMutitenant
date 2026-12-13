using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppAgentDirectoryService
{
    Task<Result<PagedResult<WhatsAppAgentListItemResponse>>> ListAsync(ConversationAgentListRequest query, CancellationToken ct);
    Task<Result<WhatsAppAgentDetailResponse>> GetAsync(Guid id, CancellationToken ct);
    Task<Result<WhatsAppAgentFilterCountsResponse>> CountAsync(string? search, CancellationToken ct);
    Task<Result<ConversationAgentVersions>> SaveAsync(Guid id, ConversationAgentConfig config, CancellationToken ct);
    Task<Result<VersionResponse>> SetActiveAsync(Guid id, bool active, uint? version, CancellationToken ct);
    Task<Result<IdempotentReplayResponse<WhatsAppAgentDetailResponse>>> CreateAsync(string? name, CancellationToken ct);
    Task<Result<ConversationAgentTestResult>> TestAsync(Guid id, WhatsAppInbox inbox, IReadOnlyList<string> messages, CancellationToken ct);
}
