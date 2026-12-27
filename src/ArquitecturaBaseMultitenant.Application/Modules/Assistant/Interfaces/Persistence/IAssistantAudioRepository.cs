using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Las grabaciones que una persona le mandó al Asistente en una organización: guardarlas, tomarlas de a una y sacarlas.</summary>
public interface IAssistantAudioRepository
{
    Task LockRequestAsync(Guid requestId, CancellationToken ct);
    Task<AssistantAudio?> FindAsync(Guid requestId, bool forUpdate, CancellationToken ct);
    /// <summary>Las que nadie usó en una consulta y se guardaron antes de esa hora, de a cien.</summary>
    Task<IReadOnlyList<AssistantAudio>> ListUnboundAsync(DateTime beforeUtc, Guid? after, CancellationToken ct);
    /// <summary>Borra juntas las de una conversación o una cuenta. Devuelve sus archivos y los cobros que quedaron abiertos.</summary>
    Task<IReadOnlyList<RemovedAssistantAudioRow>> RemoveOwnedAsync(Guid ownerUserId, Guid? conversationId, CancellationToken ct);
    Task<bool> HasBoundAsync(Guid owner, Guid conversationId, CancellationToken ct);
    void AttachToMessage(Guid messageId, Guid requestId);
    void Add(AssistantAudio audio);
    void Remove(AssistantAudio audio);
}
