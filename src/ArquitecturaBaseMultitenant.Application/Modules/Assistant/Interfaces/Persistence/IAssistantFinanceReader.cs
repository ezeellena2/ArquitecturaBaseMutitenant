using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

/// <summary>Agregaciones técnicas; la futura gestión HTTP autoriza su caso de uso antes de invocarlas.</summary>
public interface IAssistantFinanceReader
{
    Task<IReadOnlyList<AssistantFinancialAggregateRow>> ListPlatformAsync(DateTime startUtc, DateTime endUtc, CancellationToken ct);
    Task<IReadOnlyList<AssistantFinancialAggregateRow>> ListBusinessAsync(DateTime startUtc, DateTime endUtc, CancellationToken ct);
    /// <summary>
    /// Las filas del cupo de una persona que cuentan en <paramref name="nowUtc"/> o más adelante: la del día que corre y, si cambió
    /// la zona horaria, las de otras fechas. Cuáles suman ahora lo decide <c>AssistantQuotaDayResolver.Tally</c>.
    /// </summary>
    Task<IReadOnlyList<AssistantDailyQuotaUsageRow>> ListDailyQuotaAsync(Guid userId, Guid? organizationId, AssistantMode mode, DateOnly day,
        DateTime nowUtc, CancellationToken ct);
    Task<AssistantBudgetMonthRow?> FindLatestMonthAsync(DateTime nowUtc, CancellationToken ct);
    Task<AssistantBudgetMonthRow?> FindLatestPersonalMonthAsync(DateTime nowUtc, CancellationToken ct);
    Task<AssistantMonthCostRow> FindMonthCostAsync(Guid monthId, AssistantKeyFunding funding, CancellationToken ct);
    Task<Money?> FindPersonalUsedCostAsync(Guid monthId, CancellationToken ct);
    /// <summary>Lo reservado y lo gastado de un mes de la organización con esa forma de pago, como lo suma la admisión de un turno.</summary>
    Task<decimal> FindCommittedAndReservedAmountAsync(Guid monthId, AssistantKeyFunding funding, CancellationToken ct);
    Task<decimal> FindPersonalCommittedAndReservedAmountAsync(Guid monthId, CancellationToken ct);
}
