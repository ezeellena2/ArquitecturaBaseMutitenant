using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Borrado físico por lotes del outbox vencido (30 días), excluyendo invitaciones pendientes (organización y operador)
/// y filas en tránsito o con reintentos vigentes.
/// </summary>
public interface IOutboxRetentionRepository
{
    /// <summary>
    /// Devuelve hasta <paramref name="limit"/> filas terminadas elegibles anteriores a <paramref name="cutoffUtc"/>, sin las de
    /// <paramref name="excludedIds"/> (las retenidas en la vuelta porque su organización no pudo consolidar).
    /// </summary>
    Task<IReadOnlyList<OutboxRetentionItem>> ListExpiredBatchAsync(DateTime cutoffUtc, int limit, IReadOnlyCollection<Guid> excludedIds,
        CancellationToken cancellationToken);

    /// <summary>Reclama bajo lock (<c>FOR UPDATE SKIP LOCKED</c>) las filas de <paramref name="ids"/> que siguen siendo elegibles.</summary>
    Task<IReadOnlyList<OutboxRetentionItem>> LockExpiredBatchByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime cutoffUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Borra físicamente las filas bloqueadas del lote que siguen elegibles con <paramref name="cutoffUtc"/> y devuelve cuántas
    /// eliminó (con <c>platform.purge_outbox_messages</c>: mt_app no borra la cola directo).
    /// </summary>
    Task<int> DeleteByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime cutoffUtc, CancellationToken cancellationToken);
}
