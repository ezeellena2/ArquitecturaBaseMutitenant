using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public sealed record DeletedFormDocumentRow(Guid Id, Guid FileId);

public interface IFormDocumentRetentionRepository
{
    Task<bool> HasDueAsync(DateTime proposedBeforeUtc, DateTime discardedBeforeUtc, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListDueTenantIdsAsync(DateTime nowUtc, CancellationToken ct);
    Task<Guid[]> LockDueAsync(DateTime proposedBeforeUtc, DateTime discardedBeforeUtc, CancellationToken ct);
    Task<IReadOnlyList<FormDocument>> ListProposalsAsync(Guid[] lockedIds, DateTime proposedBeforeUtc, CancellationToken ct);
    Task<IReadOnlyList<DeletedFormDocumentRow>> DeleteDueAsync(Guid[] lockedIds, DateTime discardedBeforeUtc, CancellationToken ct);
}
