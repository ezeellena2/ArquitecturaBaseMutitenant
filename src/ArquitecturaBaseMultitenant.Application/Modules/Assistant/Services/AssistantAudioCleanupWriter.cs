using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Saca las grabaciones de una conversación, de una cuenta o de una carga que quedó suelta. Las de una conversación o una cuenta salen juntas:
/// quien le habla al Asistente por años junta miles.
/// </summary>
internal sealed class AssistantAudioCleanupWriter(IAssistantAudioRepository repository, AssistantAudioWriter writer)
{
    /// <summary>Las que una consulta nombró: ya se transcribieron y su cobro está cerrado.</summary>
    internal Task RemoveConversationAsync(Guid owner, Guid conversationId, CancellationToken ct) => writer.RemoveOwnedAsync(owner, conversationId, ct);

    /// <summary>También la que quedó a medio transcribir: su cobro lo cierra la baja, con los demás que hayan quedado abiertos.</summary>
    internal Task RemoveAccountAsync(Guid owner, CancellationToken ct) => writer.RemoveOwnedAsync(owner, conversationId: null, ct);

    internal async Task<int> RemoveUnboundAsync(Guid requestId, DateTime beforeUtc, CancellationToken ct)
    {
        if (await repository.FindAsync(requestId, true, ct) is not { ConversationId: null } row || row.CreatedAtUtc > beforeUtc) return 0;
        await writer.RemoveAsync(row, ct);
        return 1;
    }
}
