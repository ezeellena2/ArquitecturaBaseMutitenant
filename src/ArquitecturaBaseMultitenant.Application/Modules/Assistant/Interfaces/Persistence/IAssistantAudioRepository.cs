using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantAudioRepository
{
    Task LockRequestAsync(Guid requestId, CancellationToken ct);
    Task<AssistantAudio?> FindAsync(Guid requestId, bool forUpdate, CancellationToken ct);
    Task<IReadOnlyList<AssistantAudio>> ListForCleanupAsync(Guid? ownerUserId, Guid? conversationId, DateTime? beforeUtc, Guid? after, CancellationToken ct);
    Task<bool> HasBoundAsync(Guid owner, Guid conversationId, CancellationToken ct);
    void AttachToMessage(Guid messageId, Guid requestId);
    void Add(AssistantAudio audio);
    void Remove(AssistantAudio audio);
}
