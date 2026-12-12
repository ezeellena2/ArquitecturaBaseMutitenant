using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantAgentRepository
{
    Task LockAsync(CancellationToken ct);
    Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct);
    Task<AssistantAgent?> FindAsync(Guid? agentId, bool track, CancellationToken ct);
    Task<PagedResult<ConversationAgentIdentity>> ListAsync(ConversationAgentListRequest request, CancellationToken ct);
    Task<ConversationAgentFilterCounts> CountAsync(string? search, CancellationToken ct);
    Task<bool> HasMultipleActiveAsync(CancellationToken ct);
    Task<IReadOnlyList<ConversationAgentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task<AssistantKnowledge?> FindKnowledgeAsync(bool track, CancellationToken ct);
    void Add(AssistantAgent agent);
    void Add(AssistantKnowledge knowledge);
}
