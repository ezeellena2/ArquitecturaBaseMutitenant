using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Todas las escrituras requieren la UOW del caller y su binding original; nunca consultan chats.</summary>
public interface IAssistantFinanceRepository
{
    Task LockAsync(AssistantFinancialBinding binding, Guid operationId, CancellationToken ct);
    Task<AssistantFinancialOperation?> GetOperationAsync(AssistantFinancialBinding binding, Guid operationId, CancellationToken ct);
    Task<AssistantPlatformKeyDailyQuota?> GetPlatformQuotaAsync(Guid userId, Guid? organizationId, DateOnly dayUtc, CancellationToken ct);
    Task<AssistantOwnKeyDailyQuota?> GetOwnQuotaAsync(Guid userId, DateOnly dayUtc, CancellationToken ct);
    /// <summary>
    /// Las otras filas del cupo de la persona, sin la de <paramref name="day"/>, como las lee la admisión después de tomar su turno:
    /// las de otra fecha que todavía no terminaron donde se contaron, y las que ya tiene una fecha que viene.
    /// </summary>
    Task<IReadOnlyList<AssistantDailyQuotaUsageRow>> ListOtherQuotaDaysAsync(Guid userId, Guid? organizationId, AssistantKeyFunding funding,
        DateOnly day, DateTime nowUtc, CancellationToken ct);
    Task<AssistantBudgetMonth?> GetLatestMonthAsync(Guid organizationId, DateTime nowUtc, CancellationToken ct);
    Task<AssistantBudgetMonth?> GetLatestPersonalMonthAsync(DateTime nowUtc, CancellationToken ct);
    /// <summary>El mes de un aviso del tope, también si se creó en esta UOW; los meses no cambian.</summary>
    Task<AssistantBudgetMonth?> GetMonthAsync(Guid monthId, CancellationToken ct);
    Task<decimal> GetCommittedAndReservedAmountAsync(Guid monthId, AssistantKeyFunding funding, CancellationToken ct);
    Task<decimal> GetCommittedCostAsync(Guid monthId, AssistantKeyFunding funding, CancellationToken ct);
    Task<IReadOnlyList<AssistantFinancialCall>> ListCallsAsync(Guid operationId, CancellationToken ct);
    void Add(AssistantFinancialOperation operation);
    void Add(AssistantPlatformKeyDailyQuota quota);
    void Add(AssistantOwnKeyDailyQuota quota);
    void Add(AssistantBudgetMonth month);
    void Add(AssistantFinancialCall call);
    void Add(AssistantUsageFact fact);
}
