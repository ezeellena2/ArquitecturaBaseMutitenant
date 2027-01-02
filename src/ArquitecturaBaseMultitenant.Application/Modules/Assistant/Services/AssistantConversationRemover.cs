using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Borra una conversación con todo lo suyo: lo que guardó cada pedido, sus grabaciones y sus archivos. Es lo mismo si la borra su dueño o si
/// venció, y quien la borra ya la releyó con su lock.
/// </summary>
internal sealed class AssistantConversationRemover(IAssistantConversationRepository conversations, IPlatformAssistantConversationRepository platform,
    IAssistantDurableRepository durable, AssistantAudioCleanupWriter audio, AssistantFileReleaseIssuer releases,
    AssistantTurnSignalIssuer signals)
{
    /// <summary>Verdadero si soltó archivos: quien la borra decide cuándo pedir que salgan del almacén.</summary>
    internal async Task<bool> RemoveAsync(IAssistantConversation row, Access access, CancellationToken ct)
    {
        if (row is AssistantConversation own) await signals.AnnounceRemovalAsync(own, ct);
        var released = await releases.StageConversationAsync(row.OwnerUserId, access, row.Id, ct);
        await durable.RemoveContentAsync(row.OwnerUserId, access, row.Id, ct);
        if (access == Access.Business) await audio.RemoveConversationAsync(row.OwnerUserId, row.Id, ct);
        // Global technical work survives this cascade long enough to settle accounting.
        if (row is PlatformAssistantConversation global) platform.Remove(global);
        else conversations.Remove((AssistantConversation)row);
        return released;
    }
}
