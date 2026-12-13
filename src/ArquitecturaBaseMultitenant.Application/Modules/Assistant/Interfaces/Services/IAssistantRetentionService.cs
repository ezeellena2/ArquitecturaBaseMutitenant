using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

public interface IAssistantRetentionService
{
    Task<Result<int>> PurgeAsync(AssistantConversationRetentionRow candidate, DateTime cutoffUtc, CancellationToken ct);
    Task<Result> CompleteCleanupAsync(Guid id, CancellationToken ct);
    /// <summary>Borra un adjunto que quedó sin mensaje y deja su archivo en la limpieza; 0 si un mensaje lo ató o ya no está.</summary>
    Task<Result<int>> PurgeUnboundAudioAsync(Guid requestId, DateTime beforeUtc, CancellationToken ct);
    Task<Result<int>> PurgeUnboundAttachmentAsync(AssistantUnboundAttachmentRetentionRow candidate, CancellationToken ct);
}
