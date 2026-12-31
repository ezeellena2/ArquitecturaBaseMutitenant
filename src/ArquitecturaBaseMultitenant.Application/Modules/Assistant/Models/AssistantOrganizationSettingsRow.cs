using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Reúne los valores guardados del Asistente de una organización para construir su configuración.</summary>
public sealed record AssistantOrganizationSettingsRow(AssistantMode Mode, Guid ModelId, AssistantEffort Effort,
    int DailyMessageLimit, Money? MonthlyBudget, int RetentionDays, bool HasKey, string? MaskedKeySuffix, uint Version, string? ProviderIssueCode = null)
{
    public bool EmployeeWhatsAppEnabled { get; init; }
}
