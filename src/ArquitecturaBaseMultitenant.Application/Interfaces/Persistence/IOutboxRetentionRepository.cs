using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Retention;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Borrado físico por lotes del outbox vencido (30 días), excluyendo invitaciones pendientes (organización y operador)
/// y filas en tránsito o con reintentos vigentes. El plazo cuenta desde el cierre (<c>OutboxMessage.ClosedAtUtc</c>); lo que cerró
/// una versión anterior no lo tiene y cuenta desde el envío o, sin envío, desde lo último entre el alta y el vencimiento.
/// </summary>
public interface IOutboxRetentionRepository
{
    /// <summary>
    /// Devuelve hasta <paramref name="limit"/> filas terminadas elegibles cerradas antes de <paramref name="cutoffUtc"/>, por su
    /// cierre y su Id, después de <paramref name="after"/>.
    /// </summary>
    Task<IReadOnlyList<OutboxRetentionItem>> ListExpiredBatchAsync(DateTime cutoffUtc, RetentionCursor? after, int limit,
        CancellationToken cancellationToken);

    /// <summary>Reclama bajo lock (<c>FOR UPDATE SKIP LOCKED</c>) las filas de <paramref name="ids"/> que siguen siendo elegibles.</summary>
    Task<IReadOnlyList<OutboxRetentionItem>> LockExpiredBatchByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime cutoffUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Borra físicamente las filas bloqueadas del lote que siguen elegibles con <paramref name="cutoffUtc"/> y devuelve cuántas
    /// eliminó (con <c>platform.purge_outbox_messages</c>: mt_app no borra la cola directo).
    /// </summary>
    Task<int> DeleteByIdsAsync(IReadOnlyCollection<Guid> ids, DateTime cutoffUtc, CancellationToken cancellationToken);
}
