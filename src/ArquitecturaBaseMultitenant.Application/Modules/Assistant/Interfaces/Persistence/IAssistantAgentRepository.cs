using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantAgentRepository
{
    Task LockAsync(CancellationToken ct);
    Task<AssistantAgent?> FindPrimaryAsync(bool track, CancellationToken ct);
    Task<AssistantKnowledge?> FindKnowledgeAsync(bool track, CancellationToken ct);
    void Add(AssistantAgent agent);
    void Add(AssistantKnowledge knowledge);
}
