using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record UpdateOrganizationAssistantSettingsRequest(AssistantMode? Mode, Guid? ModelId, AssistantEffort? Effort, int? DailyMessageLimit, Money? MonthlyBudget, AssistantKeyAction? KeyAction, string? ApiKey, uint? Version)
{
    /// <summary>Si no se recibió el campo, conserva la decisión de la organización.</summary>
    public bool? EmployeeWhatsAppEnabled { get; init; }

    public override string ToString() => "UpdateOrganizationAssistantSettingsRequest { [REDACTED] }";
}
