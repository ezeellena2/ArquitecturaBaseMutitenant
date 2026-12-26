using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Qué tiene para borrar el Asistente en el alcance actual, por antigüedad o porque alguien lo soltó.</summary>
public interface IAssistantRetentionRepository
{
    Task<IReadOnlyList<Guid>> ListDueTenantIdsAsync(DateTime cutoffUtc, DateTime unboundBeforeUtc, CancellationToken ct);
    Task<int> RetentionDaysAsync(CancellationToken ct);
    Task<IReadOnlyList<AssistantConversationRetentionRow>> ListExpiredAsync(DateTime cutoffUtc, Guid? after, CancellationToken ct);
    /// <summary>
    /// Hasta <paramref name="limit"/> archivos soltados del alcance actual, al azar: si empezara siempre por los mismos, unos pocos que el
    /// almacén deja colgados gastarían el plazo de cada intento.
    /// </summary>
    Task<IReadOnlyList<AssistantFileCleanupRow>> SampleCleanupAsync(int limit, CancellationToken ct);
    /// <summary>Si en el alcance actual queda algún archivo soltado sin borrar.</summary>
    Task<bool> HasCleanupAsync(CancellationToken ct);
    /// <summary>
    /// Los adjuntos sin mensaje del alcance actual subidos antes de <paramref name="createdBeforeUtc"/>, de a 100 por id, después de
    /// <paramref name="after"/> (ADR 0064 §5).
    /// </summary>
    Task<IReadOnlyList<AssistantUnboundAttachmentRetentionRow>> ListUnboundAttachmentsAsync(DateTime createdBeforeUtc, Guid? after, CancellationToken ct);
    Task RemoveCleanupAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    /// <summary>De esas claves, las que tienen un adjunto en cualquier organización o en Plataforma.</summary>
    Task<IReadOnlyList<string>> ListReferencedStorageKeysAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct);
}
