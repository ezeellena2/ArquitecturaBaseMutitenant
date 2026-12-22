using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantBudgetAlertRepository
{
    Task<AssistantBudgetAlert?> FindAsync(Guid monthId, AssistantKeyFunding funding, int threshold, CancellationToken ct);
    Task<IReadOnlyList<Guid>> ListPendingAsync(DateTime nowUtc, Guid? after, int limit, CancellationToken ct);
    void TrackDelivery(Guid alertId, Guid messageId, Guid? userId, string address);
    Task<AssistantBudgetDispatch?> DispatchAsync(Guid messageId, string destination, CancellationToken ct);
    Task SettleAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct);
    Task<AssistantBudgetAlert?> ClaimAsync(Guid id, CancellationToken ct);
    void Add(AssistantBudgetAlert alert);
}

public sealed record AssistantBudgetDispatch(AssistantBudgetAlert Alert, AssistantBudgetMonth Month, Guid? UserId);
