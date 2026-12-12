using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

public interface IConversationTopicActionReader<TTopic> where TTopic : ConversationTopic
{
    Task<AssistantActionTargetView?> FindPendingAsync(Guid id, CancellationToken ct);
    Task<AssistantActionTargetView?> FindPendingAsync(string key, CancellationToken ct);
}
