using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record UpdatePlatformAssistantSettingsRequest(Guid? DefaultModelId, IReadOnlyList<Guid>? AllowedModelIds, AssistantEffort? Effort, int? DailyMessageLimit, Money? MonthlyOrganizationBudget, Money? MonthlyPersonalBudget, bool? PersonalEnabled, int? RetentionDays, AssistantKeyAction? KeyAction, string? ApiKey, uint? Version)
{
    public int? MaxReplyLength { get; init; }
    public int? MaxRepliesPerDay { get; init; }
    public int? MaxFormOffersPerDay { get; init; }

    public override string ToString() => "UpdatePlatformAssistantSettingsRequest { [REDACTED] }";
}
