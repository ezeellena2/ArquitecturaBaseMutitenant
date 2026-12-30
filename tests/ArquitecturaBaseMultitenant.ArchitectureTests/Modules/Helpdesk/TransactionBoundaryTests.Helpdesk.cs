namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>SP-04 y SP-15. Limpieza en bloque del período al salir y de la autoría al cumplir la baja de cuenta.</summary>
public sealed partial class TransactionBoundaryTests
{
    // Tablas sin borrado lógico ni auditoría de contenido privado. HelpdeskAccountDeletionTests comprueba la transacción,
    // su reversión y la equivalencia con RemoveAuthor para los pedidos entregados y los pendientes.
    static partial void ContributeHelpdeskBulkWrites(HashSet<(string Owner, string Method)> operations)
    {
        const string cleanup = "ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories.HelpdeskAccountDeletionCleanupRepository";
        operations.Add((cleanup, "ExecuteUpdateAsync"));
        operations.Add((cleanup, "ExecuteDeleteAsync"));
        // La misma baja quita la atribución y detiene los mensajes no entregados en esa organización.
        operations.Add(("ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories.HelpdeskMessageRepository", "ExecuteUpdateAsync"));
    }
}
