using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantRetentionRepository
{
    Task<IReadOnlyList<Guid>> ListTenantIdsAsync(CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListDueTenantIdsAsync(DateTime cutoffUtc, DateTime unboundBeforeUtc, CancellationToken ct);
    Task<int> RetentionDaysAsync(CancellationToken ct);
    Task<IReadOnlyList<AssistantConversationRetentionRow>> ListExpiredAsync(DateTime cutoffUtc, Guid? after, CancellationToken ct);
    Task<IReadOnlyList<AssistantFileCleanupRow>> ListCleanupAsync(RetentionCursor? after, CancellationToken ct);
    /// <summary>
    /// Los adjuntos sin mensaje del alcance actual subidos antes de <paramref name="createdBeforeUtc"/>, de a 100 por id, después de
    /// <paramref name="after"/> (ADR 0064 §5).
    /// </summary>
    Task<IReadOnlyList<AssistantUnboundAttachmentRetentionRow>> ListUnboundAttachmentsAsync(DateTime createdBeforeUtc, Guid? after, CancellationToken ct);
    Task RemoveCleanupAsync(Guid id, CancellationToken ct);
    Task<IReadOnlyList<string>> ListReferencedStorageKeysAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct);
}
