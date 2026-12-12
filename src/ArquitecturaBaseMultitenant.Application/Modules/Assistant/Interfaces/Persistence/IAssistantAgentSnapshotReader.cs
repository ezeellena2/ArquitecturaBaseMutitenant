using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantAgentSnapshotReader
{
    Task<AssistantAgentSnapshotRow> ReadAsync(Guid id, CancellationToken ct);
    Task<PagedResult<ConversationAgentActionTargetRow>> ListTargetsAsync(ConversationAgentListRequest request, CancellationToken ct);
}
