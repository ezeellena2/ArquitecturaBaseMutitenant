using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Lecturas con seguimiento y limpieza EF en la transacción y el alcance del llamador durante la baja de cuenta (E14, §6.9 y B11).</summary>
public interface IFormsAccountDeletionCleanupRepository
{
    void RequireTransaction();

    Task<IReadOnlyList<FormRecord>> ListRespondentRecordsForUpdateAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<FormWorkLease>> ListWorkLeasesAsync(Guid userId, CancellationToken ct);

    void RemoveWorkLeases(IEnumerable<FormWorkLease> leases);
}
