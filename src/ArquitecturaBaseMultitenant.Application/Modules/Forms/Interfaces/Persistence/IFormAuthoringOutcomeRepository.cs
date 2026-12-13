using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormAuthoringOutcomeRepository
{
    Task LockAsync(Guid proposalId, CancellationToken ct);
    Task<FormAuthoringOutcome?> FindAsync(Guid proposalId, Guid turnId, Guid requester, CancellationToken ct);
    Task<IReadOnlyList<FormAuthoringOutcomeRow>> ListAsync(Guid requester, IReadOnlyCollection<Guid> proposalIds, CancellationToken ct);
    Task LockCatalogNamesAsync(CancellationToken ct);
    Task<bool> NameExistsAsync(FormAuthoringKind kind, string name, CancellationToken ct);
    void Add(FormAuthoringOutcome outcome);
}

public sealed record FormAuthoringOutcomeRow(Guid ProposalId, Guid CreatedId, FormAuthoringKind Kind);
