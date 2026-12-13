using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantRetentionWriter(IAssistantDurableRepository durable, IAssistantConversationRepository conversations,
    IPlatformAssistantConversationRepository platform, IAssistantAttachmentRepository attachments, AssistantAudioCleanupWriter audio, TimeProvider clock)
{
    internal async Task<int> PurgeAsync(AssistantConversationRetentionRow candidate, DateTime cutoffUtc, CancellationToken ct)
    {
        await durable.LockAsync(candidate.OwnerUserId, candidate.Access, Guid.Empty, candidate.Id, ct);
        IAssistantConversation? row = candidate.Access == Access.Platform
            ? await platform.GetByIdAsync(candidate.OwnerUserId, candidate.Id, null, ct)
            : await conversations.GetByIdAsync(candidate.OwnerUserId, candidate.Access, candidate.Id, null, ct);
        if (row is null || row.IsSaved || row.LastActivityAtUtc > cutoffUtc) return 0;
        await durable.StageFileCleanupAsync(candidate.OwnerUserId, candidate.Access, candidate.Id, clock.GetUtcNow().UtcDateTime, ct);
        await durable.RemoveContentAsync(candidate.OwnerUserId, candidate.Access, candidate.Id, ct);
        if (candidate.Access == Access.Business) await audio.RemoveConversationAsync(candidate.OwnerUserId, candidate.Id, ct);
        if (row is PlatformAssistantConversation global) platform.Remove(global);
        else conversations.Remove((AssistantConversation)row);
        return 1;
    }

    /// <summary>
    /// Un adjunto que quedó sin mensaje (ADR 0064 §5): toma el lock de su conversación, el mismo del envío y de la subida, y lo
    /// relee. Si un mensaje lo ató en el medio o ya no está, no toca nada; si no, lo borra y deja su archivo en la limpieza.
    /// </summary>
    internal async Task<int> PurgeUnboundAttachmentAsync(AssistantUnboundAttachmentRetentionRow candidate, CancellationToken ct)
    {
        await durable.LockAsync(candidate.OwnerUserId, candidate.Access, Guid.Empty, candidate.ConversationId, ct);
        var row = await attachments.GetAsync(candidate.OwnerUserId, candidate.Access, candidate.ConversationId, candidate.Id, ct);
        if (row is null || row.MessageId is not null) return 0;
        await attachments.RemoveAsync(candidate.OwnerUserId, candidate.Access, row, row.Version, clock.GetUtcNow().UtcDateTime, ct);
        return 1;
    }
}
