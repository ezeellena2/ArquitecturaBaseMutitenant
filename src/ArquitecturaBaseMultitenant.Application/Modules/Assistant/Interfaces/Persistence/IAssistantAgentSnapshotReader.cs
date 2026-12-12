using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantAgentSnapshotReader
{
    Task<AssistantAgentSnapshotRow> ReadAsync(CancellationToken ct);
}
