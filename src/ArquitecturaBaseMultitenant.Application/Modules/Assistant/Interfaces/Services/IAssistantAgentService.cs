using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

internal interface IAssistantAgentService : IConversationAgentSettings, IConversationAgentReader
{
    Task<Result<ConversationAgentIdentity>> CreateAsync(string? name, Action<Guid>? bind, CancellationToken ct);
}
