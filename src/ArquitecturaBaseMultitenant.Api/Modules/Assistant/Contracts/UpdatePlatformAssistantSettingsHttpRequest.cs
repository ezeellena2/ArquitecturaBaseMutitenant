using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;

public sealed record UpdatePlatformAssistantSettingsHttpRequest(Guid? DefaultModelId, IReadOnlyList<Guid>? AllowedModelIds, AssistantEffort? Effort, int? DailyMessageLimit, Money? MonthlyOrganizationBudget, Money? MonthlyPersonalBudget, bool? PersonalEnabled, int? RetentionDays, AssistantKeyAction? KeyAction, string? ApiKey, uint? Version)
{
    public int? MaxReplyLength { get; init; }
    public int? MaxRepliesPerDay { get; init; }
    public int? MaxFormOffersPerDay { get; init; }
    public int? MaxConcurrentTurnsPerOrganization { get; init; }
    public int? MaxConcurrentPlatformKeyTurns { get; init; }

    public override string ToString() => "UpdatePlatformAssistantSettingsHttpRequest { [REDACTED] }";
}
