using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantAgentLimitsReader
{
    Task<AssistantAgentMaximumsRow?> ReadMaximumsAsync(CancellationToken ct);
}
