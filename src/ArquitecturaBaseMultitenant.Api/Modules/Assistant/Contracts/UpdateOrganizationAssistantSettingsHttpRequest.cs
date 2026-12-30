using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;

/// <summary>Recibe los cambios de configuración de la organización y oculta la clave al registrar el pedido.</summary>
public sealed record UpdateOrganizationAssistantSettingsHttpRequest(AssistantMode? Mode, Guid? ModelId, AssistantEffort? Effort, int? DailyMessageLimit, Money? MonthlyBudget, AssistantKeyAction? KeyAction, string? ApiKey, uint? Version)
{
    public bool? EmployeeWhatsAppEnabled { get; init; }

    public override string ToString() => "UpdateOrganizationAssistantSettingsHttpRequest { [REDACTED] }";
}
