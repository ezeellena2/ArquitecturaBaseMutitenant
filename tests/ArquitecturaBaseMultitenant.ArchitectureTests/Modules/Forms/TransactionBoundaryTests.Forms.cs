namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// C11 de la E12: la barrera de las operaciones de archivo de los catálogos se toma y se suelta en una conexión y una transacción
/// propias, como la reserva idempotente, fuera de la del servicio; no guarda el contexto de EF.
/// </summary>
public sealed partial class TransactionBoundaryTests
{
    static partial void ContributeFormsTransactionOwners(HashSet<string> owners) =>
        owners.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories.FormWorkLeaseStore");

    // E19: la baja de cuenta limpia solo etiquetas selladas del miembro en los ítems de su organización.
    // Las filas quedan en la misma UoW del llamador y no tienen auditoría ni borrado lógico.
    static partial void ContributeFormsBulkUpdateOwners(HashSet<string> owners) =>
        owners.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories.FormsAccountDeletionCleanupRepository");
}
