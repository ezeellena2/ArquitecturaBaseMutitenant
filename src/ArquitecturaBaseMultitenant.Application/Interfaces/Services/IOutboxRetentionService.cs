using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Lote de filas vencidas del outbox y, por organización, las filas que consolida antes del borrado.</summary>
public sealed record OutboxRetentionPlan(IReadOnlyList<OutboxRetentionItem> Items, IReadOnlyList<OutboxRetentionOrganization> Organizations);

/// <summary>Purga física por lotes de los mensajes terminados del outbox a los 30 días, con consolidación previa.</summary>
public interface IOutboxRetentionService
{
    /// <summary>
    /// Selecciona un lote de hasta 100 filas elegibles, sin las de <paramref name="excludedIds"/>, y las organizaciones que las
    /// consolidan antes.
    /// </summary>
    Task<Result<OutboxRetentionPlan>> PlanExpiredBatchAsync(IReadOnlyCollection<Guid> excludedIds, CancellationToken cancellationToken);

    /// <summary>Consolida en la organización activa el estado de sus envíos del lote dentro de su propia transacción.</summary>
    Task<Result> ConsolidateOrganizationBatchAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> items, CancellationToken cancellationToken);

    /// <summary>
    /// Bloquea (<c>FOR UPDATE SKIP LOCKED</c>), consolida datos globales y borra físicamente las filas elegibles de
    /// <paramref name="ids"/>. Devuelve las que borró: las demás las tiene otra transacción o ya no son elegibles.
    /// </summary>
    Task<Result<IReadOnlyList<Guid>>> PurgeBatchAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}
