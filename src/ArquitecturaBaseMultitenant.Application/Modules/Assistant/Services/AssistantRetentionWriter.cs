using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Borra lo que venció después de releerlo con su lock: la conversación que alguien retomó o guardó en el medio no se toca.</summary>
internal sealed class AssistantRetentionWriter(IAssistantDurableRepository durable, AssistantConversationResolver conversations,
    IAssistantAttachmentRepository attachments, AssistantAudioCleanupWriter audio, AssistantFileReleaseIssuer releases)
{
    internal async Task<int> PurgeAsync(AssistantConversationRetentionRow candidate, DateTime cutoffUtc, CancellationToken ct)
    {
        await durable.LockAsync(candidate.OwnerUserId, candidate.Access, Guid.Empty, candidate.Id, ct);
        var row = await conversations.FindAsync(candidate.OwnerUserId, candidate.Access, candidate.Id, null, ct);
        if (row is null || row.IsSaved || row.LastActivityAtUtc > cutoffUtc) return 0;
        await releases.StageConversationAsync(candidate.OwnerUserId, candidate.Access, candidate.Id, ct);
        await durable.RemoveContentAsync(candidate.OwnerUserId, candidate.Access, candidate.Id, ct);
        if (candidate.Access == Access.Business) await audio.RemoveConversationAsync(candidate.OwnerUserId, candidate.Id, ct);
        conversations.Remove(row);
        return 1;
    }

    /// <summary>
    /// Un adjunto que quedó sin mensaje (ADR 0064 §5): toma el lock de su conversación, el mismo del envío y de la subida, y lo
    /// relee. Si un mensaje lo ató en el medio o ya no está, no toca nada; si no, lo borra y suelta su archivo.
    /// </summary>
    internal async Task<int> PurgeUnboundAttachmentAsync(AssistantUnboundAttachmentRetentionRow candidate, CancellationToken ct)
    {
        await durable.LockAsync(candidate.OwnerUserId, candidate.Access, Guid.Empty, candidate.ConversationId, ct);
        var row = await attachments.GetAsync(candidate.OwnerUserId, candidate.Access, candidate.ConversationId, candidate.Id, ct);
        if (row is null || row.MessageId is not null) return 0;
        await releases.StageAttachmentAsync(candidate.OwnerUserId, candidate.Access, row, row.Version, ct);
        return 1;
    }
}
