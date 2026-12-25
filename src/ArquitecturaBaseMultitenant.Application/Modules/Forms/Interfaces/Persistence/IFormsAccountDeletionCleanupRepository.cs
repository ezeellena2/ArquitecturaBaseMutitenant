using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Lecturas con seguimiento y limpieza EF en la transacción y el alcance del llamador durante la baja de cuenta (E14, §6.9 y B11).</summary>
public interface IFormsAccountDeletionCleanupRepository
{
    void RequireTransaction();

    /// <summary>Las organizaciones con una ubicación atribuida a la cuenta, en todos los alcances (función de la base).</summary>
    Task<IReadOnlyList<Guid>> ListOrganizationIdsWithLocationsAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<FormRecord>> ListRecordsInvolvingUserForUpdateAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<FormActionRecipient>> ListWorkflowRecipientsForDeletionAsync(Guid userId, CancellationToken ct);

    Task ClearRowMemberLabelsAsync(Guid userId, CancellationToken ct);

    Task ClearAuthoringRequesterAsync(Guid userId, CancellationToken ct);

    Task RemoveUserLocationsAsync(Guid userId, CancellationToken ct);

    Task<IReadOnlyList<FormWorkLease>> ListWorkLeasesAsync(Guid userId, CancellationToken ct);

    void RemoveWorkLeases(IEnumerable<FormWorkLease> leases);

    /// <summary>Los ajustes del tablero de la cuenta en todos los formularios de la organización activa (E15, B9).</summary>
    Task<IReadOnlyList<FormDashboardSettings>> ListDashboardSettingsAsync(Guid userId, CancellationToken ct);

    void RemoveDashboardSettings(IEnumerable<FormDashboardSettings> settings);
}
