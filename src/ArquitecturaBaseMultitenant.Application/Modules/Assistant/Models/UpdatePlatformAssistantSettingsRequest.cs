using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record UpdatePlatformAssistantSettingsRequest(Guid? DefaultModelId, IReadOnlyList<Guid>? AllowedModelIds, AssistantEffort? Effort, int? DailyMessageLimit, Money? MonthlyOrganizationBudget, Money? MonthlyPersonalBudget, bool? PersonalEnabled, int? RetentionDays, AssistantKeyAction? KeyAction, string? ApiKey, uint? Version)
{
    /// <summary>KAN-708: las consultas a la vez, por organización y con la clave de Plataforma; sin dato, quedan como están.</summary>
    public int? MaxConcurrentTurnsPerOrganization { get; init; }
    public int? MaxConcurrentPlatformKeyTurns { get; init; }
    public int? MaxReplyLength { get; init; }
    public int? MaxRepliesPerDay { get; init; }
    public int? MaxFormOffersPerDay { get; init; }

    public override string ToString() => "UpdatePlatformAssistantSettingsRequest { [REDACTED] }";
}
