using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>
/// Lote de filas vencidas del outbox, por organización las filas que consolida antes del borrado, y desde dónde sigue el
/// próximo lote, o null si no queda nada que mirar.
/// </summary>
public sealed record OutboxRetentionPlan(IReadOnlyList<OutboxRetentionItem> Items, IReadOnlyList<OutboxRetentionOrganization> Organizations,
    RetentionCursor? Next);

/// <summary>Purga física por lotes de los mensajes terminados del outbox a los 30 días de cerrados, con consolidación previa.</summary>
public interface IOutboxRetentionService
{
    /// <summary>
    /// Selecciona un lote de hasta 100 filas elegibles después de <paramref name="after"/> y las organizaciones que las consolidan
    /// antes.
    /// </summary>
    Task<Result<OutboxRetentionPlan>> PlanExpiredBatchAsync(RetentionCursor? after, CancellationToken cancellationToken);

    /// <summary>Consolida en la organización activa el estado de sus envíos del lote dentro de su propia transacción.</summary>
    Task<Result> ConsolidateOrganizationBatchAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> items, CancellationToken cancellationToken);

    /// <summary>
    /// Bloquea (<c>FOR UPDATE SKIP LOCKED</c>), consolida datos globales y borra físicamente las filas elegibles de
    /// <paramref name="ids"/>. Devuelve cuántas borró: las demás las tiene otra transacción o ya no son elegibles.
    /// </summary>
    Task<Result<int>> PurgeBatchAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}
