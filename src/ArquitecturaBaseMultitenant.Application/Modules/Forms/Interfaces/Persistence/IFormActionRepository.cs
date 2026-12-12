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
}
