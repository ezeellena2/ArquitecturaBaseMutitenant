using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantChannelWorkRepository
{
    Task<AssistantChannelExpiryRow?> FindExpiredAsync(Guid turnId, DateTime nowUtc, CancellationToken ct);
    Task LockAsync(Guid channelId, Guid conversationId, CancellationToken ct);
    Task<AssistantTurnWork?> FindActiveAsync(Guid channelId, Guid conversationId, CancellationToken ct);
}
