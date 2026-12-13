namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public sealed record FormDocumentRetentionRow(Guid Id, bool Delete);

public interface IFormDocumentRetentionRepository
{
    Task<IReadOnlyList<Guid>> ListDueTenantIdsAsync(DateTime nowUtc, CancellationToken ct);
    Task<IReadOnlyList<FormDocumentRetentionRow>> ListDueAsync(DateTime proposedBeforeUtc, DateTime discardedBeforeUtc, CancellationToken ct);
    Task<Guid?> DeleteDueAsync(Guid id, DateTime discardedBeforeUtc, CancellationToken ct);
}
