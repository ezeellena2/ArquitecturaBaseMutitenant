using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

internal interface IAssistantAgentSimulation
{
    Task<Result<ConversationAgentTestResult>> SimulateAsync(ConversationAgentConfig config, ConversationAgentTest request, CancellationToken ct);
}
