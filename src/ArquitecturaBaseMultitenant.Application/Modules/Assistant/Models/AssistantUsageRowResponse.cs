using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record AssistantUsageRowResponse(AssistantUsageRowKind Kind, Guid? OrganizationId, Guid? PersonId, DateOnly? Day, string DisplayName, int Queries, long InputTokens, long OutputTokens, long CacheWriteTokens, long CacheReadTokens, Money Cost, int? DailyLimit, Money? MonthlyBudget, AssistantDailyUsageResponse? DailyUsage, int? PeopleCount, AssistantMode? FundingMode, AssistantBudgetProgressResponse? BudgetProgress)
{
    /// <summary>
    /// La fila nombra a una persona que sigue teniendo su cuenta. Sin nombre no se anota a nadie: después de una baja, el identificador que
    /// queda en el gasto ya no es el de una cuenta.
    /// </summary>
    [JsonIgnore]
    public bool NamesPerson { get; init; }
}
