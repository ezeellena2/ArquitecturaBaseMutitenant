using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>
/// Las respuestas guardadas para repetir un pedido al Asistente: cuáles vencieron, vaciarlas y quitar las de una cuenta que se borra.
/// </summary>
public interface IAssistantSnapshotRetentionRepository
{
    Task<IReadOnlyList<AssistantSnapshotRetentionCandidate>> ListExpiredAsync(DateTime nowUtc, int limit, CancellationToken ct,
        AssistantSnapshotRetentionCandidate? after = null);
    /// <summary>
    /// Vacía de una vez las copias vencidas del alcance activo y quita sus índices, sin leer su contenido. Saltea las que otro tiene
    /// tomadas. Un documento ocupado hace fallar el lote entero. Devuelve cuántas quedaron resueltas.
    /// </summary>
    Task<int> PurgeExpiredAsync(IReadOnlyCollection<Guid> operationIds, DateTime nowUtc, CancellationToken ct);
    Task RemoveIndicesAsync(IReadOnlyList<Guid> operationIds, CancellationToken ct);
    Task<IReadOnlyList<AssistantDurableOperationBase>> LockAccountOperationsAsync(Guid userId, CancellationToken ct);
    void RemoveOperation(AssistantDurableOperationBase operation);
}
