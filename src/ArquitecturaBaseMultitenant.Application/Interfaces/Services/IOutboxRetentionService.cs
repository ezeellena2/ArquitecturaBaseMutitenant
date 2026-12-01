using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Lote de filas vencidas del outbox junto con las organizaciones que deben consolidar antes del borrado.</summary>
public sealed record OutboxRetentionPlan(IReadOnlyList<OutboxRetentionItem> Items, IReadOnlyList<Guid> OrganizationIds);

/// <summary>Purga física por lotes de los mensajes terminados del outbox a los 30 días, con consolidación previa.</summary>
public interface IOutboxRetentionService
{
    /// <summary>Selecciona un lote de hasta 100 filas elegibles y las organizaciones afectadas para consolidarlas antes.</summary>
    Task<Result<OutboxRetentionPlan>> PlanExpiredBatchAsync(CancellationToken cancellationToken);

    /// <summary>Consolida en la organización activa el estado de los envíos del lote dentro de su propia transacción.</summary>
    Task<Result> ConsolidateOrganizationBatchAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> items, CancellationToken cancellationToken);

    /// <summary>Bloquea, consolida datos globales y borra físicamente las filas elegibles de <paramref name="ids"/>.</summary>
    Task<Result<int>> PurgeBatchAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}
