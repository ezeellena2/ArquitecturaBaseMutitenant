using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

public interface IConversationAgentReader
{
    Task<Result<ConversationAgentConfig>> GetAsync(CancellationToken ct);
}
