using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Agregaciones técnicas; la futura gestión HTTP autoriza su caso de uso antes de invocarlas.</summary>
public interface IAssistantFinanceReader
{
    Task<IReadOnlyList<AssistantFinancialAggregateRow>> ListPlatformAsync(DateTime startUtc, DateTime endUtc, CancellationToken ct);
    Task<IReadOnlyList<AssistantFinancialAggregateRow>> ListBusinessAsync(DateTime startUtc, DateTime endUtc, CancellationToken ct);
    Task<AssistantDailyQuotaUsageRow> FindDailyQuotaAsync(Guid userId, Guid? organizationId, AssistantMode mode, DateOnly dayUtc, CancellationToken ct);
    Task<AssistantBudgetMonthRow?> FindLatestMonthAsync(DateTime nowUtc, CancellationToken ct);
    Task<AssistantBudgetMonthRow?> FindLatestPersonalMonthAsync(DateTime nowUtc, CancellationToken ct);
    Task<AssistantMonthCostRow> FindMonthCostAsync(Guid monthId, AssistantKeyFunding funding, CancellationToken ct);
    Task<Money?> FindPersonalUsedCostAsync(Guid monthId, CancellationToken ct);
    /// <summary>Lo reservado y lo gastado de un mes de la organización con esa forma de pago, como lo suma la admisión de un turno.</summary>
    Task<decimal> FindCommittedAndReservedAmountAsync(Guid monthId, AssistantKeyFunding funding, CancellationToken ct);
    Task<decimal> FindPersonalCommittedAndReservedAmountAsync(Guid monthId, CancellationToken ct);
}
