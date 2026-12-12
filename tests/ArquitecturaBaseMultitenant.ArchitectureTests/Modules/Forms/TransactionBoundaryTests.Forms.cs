namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// C11 de la E12: la barrera de las operaciones de archivo de los catálogos se toma y se suelta en una conexión y una transacción
/// propias, como la reserva idempotente, fuera de la del servicio; no guarda el contexto de EF.
/// </summary>
public sealed partial class TransactionBoundaryTests
{
    static partial void ContributeFormsTransactionOwners(HashSet<string> owners) =>
        owners.Add("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories.FormWorkLeaseStore");

    // La baja limpia las etiquetas de ítems (E19) y borra las coordenadas del miembro (E20), en la organización y UoW del llamador.
    // Esas filas no tienen auditoría ni borrado lógico.
    static partial void ContributeFormsBulkWrites(HashSet<(string Owner, string Method)> operations)
    {
        const string cleanup = "ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories.FormsAccountDeletionCleanupRepository";
        operations.Add((cleanup, "ExecuteUpdateAsync"));
        operations.Add((cleanup, "ExecuteDeleteAsync"));
        // E21: se retira la fila bloqueada del índice parcial antes de insertar su reemplazo.
        operations.Add(("ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories.FormRecordRepository", "ExecuteUpdateAsync"));
    }
}
