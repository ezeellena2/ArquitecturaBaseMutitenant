using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

public interface IAssistantBudgetAlertRepository
{
    Task<AssistantBudgetAlert?> FindAsync(Guid monthId, AssistantKeyFunding funding, int threshold, CancellationToken ct);

    /// <summary>
    /// Los avisos que siguen sin salir ni vencer, por id y desde <paramref name="after"/>: los de esas organizaciones o, sin ellas, los de
    /// todas, y los que paga esa clave o, sin ella, los de las dos.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListPendingAsync(IReadOnlyCollection<Guid>? organizationIds, AssistantKeyFunding? funding, DateTime nowUtc,
        Guid? after, int limit, CancellationToken ct);

    void TrackDelivery(Guid alertId, Guid messageId, Guid? userId, string address);
    Task<AssistantBudgetDispatch?> DispatchAsync(Guid messageId, string destination, CancellationToken ct);
    Task SettleAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken ct);
    Task<AssistantBudgetAlert?> ClaimAsync(Guid id, CancellationToken ct);
    void Add(AssistantBudgetAlert alert);
}

public sealed record AssistantBudgetDispatch(AssistantBudgetAlert Alert, AssistantBudgetMonth Month, Guid? UserId);
