using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAgentCreator(IAssistantAgentService agents, IDurableIdempotencyWriter durable)
    : IConversationAgentCreationService
{
    public Task<Result<ConversationAgentIdentity>> CreateBoundAsync(string? name, CancellationToken ct) =>
        agents.CreateAsync(name, id => durable.Bind(IConversationAgentCreationService.ReferenceKind, id), ct);
}
