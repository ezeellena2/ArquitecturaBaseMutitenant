using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

/// <summary>Filas de negocio y orden de las acciones de una respuesta, bajo el alcance activo de RLS.</summary>
public interface IFormActionRepository
{
    void AddRange(IReadOnlyCollection<FormActionExecution> executions);
    Task<FormActionExecution?> FindAsync(Guid executionId, CancellationToken ct);
    Task<FormActionExecution?> LockAsync(Guid executionId, CancellationToken ct);
    Task<FormActionRecipient?> LockRecipientAsync(Guid executionId, Guid recipientId, CancellationToken ct);
    Task<bool> MatchesAsync(Guid recordId, IReadOnlyList<FormRecordConditionFilter> conditions, CancellationToken ct);
    Task<bool> HasUnfinishedPredecessorAsync(FormActionExecution execution, CancellationToken ct);
    Task<bool> HasUnresolvedRecipientsAsync(Guid executionId, CancellationToken ct);
    Task<Guid?> FindNextAsync(FormActionExecution execution, CancellationToken ct);
    Task<IReadOnlyList<FormActionReadyRow>> ListReadyAsync(DateTime? createdBeforeUtc, IReadOnlyCollection<FormRuleActionKind> supported,
        int limit, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListOrganizationsWithReadyActionsAsync(DateTime createdBeforeUtc, DateTime nowUtc,
        IReadOnlyCollection<FormRuleActionKind> supported, int limit, CancellationToken ct);

    /// <summary>
    /// Las listas de <see cref="ListReadyAsync"/> que no esperan su turno (<c>NextAttemptAtUtc</c> nula): las de antes de la
    /// migración y las que la versión anterior despertó solo con su sobre (ADR 0060). El rescate las despierta.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListDormantReadyAsync(DateTime createdBeforeUtc, IReadOnlyCollection<FormRuleActionKind> supported,
        int limit, CancellationToken ct);

    Task<IReadOnlyList<Guid>> ListDormantPageAsync(DateTime activatedAtUtc, IReadOnlyCollection<FormRuleActionKind> supported,
        Guid after, int take, CancellationToken ct);

    /// <summary>Las organizaciones activas con Formularios y alguna acción vencida hace más de <paramref name="dueBeforeUtc"/> (ADR 0080 §4).</summary>
    Task<IReadOnlyList<Guid>> ListOrganizationsWithDueActionsAsync(DateTime dueBeforeUtc, DateTime nowUtc, int limit, CancellationToken ct);

    /// <summary>
    /// Reclama la acción vencida más vieja del alcance activo con <c>FOR NO KEY UPDATE SKIP LOCKED</c> y corre su próxima vez a
    /// <paramref name="claimedUntilUtc"/> (ADR 0080). Requiere la transacción del llamador.
    /// </summary>
    Task<OrganizationTurnItem?> ClaimNextDueAsync(DateTime nowUtc, DateTime claimedUntilUtc, CancellationToken ct);

    /// <summary>La próxima vez más cercana de lo que el turno del alcance activo tiene pendiente, o null si no tiene nada.</summary>
    Task<DateTime?> FindNextDueAtUtcAsync(CancellationToken ct);
}
