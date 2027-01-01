using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Los topes se revisan juntos. El motivo solo viaja al evento del operador.</summary>
public sealed record UpdateHelpdeskSettingsRequest(int? RequestsPerHour, int? MaxCaptures, int? MaxCaptureMegabytes,
    int? ClosedRetentionDays, int? InactiveRetentionDays, uint? Version, string? Reason, int? ConfirmationDays = null,
    int? DailyIncidentLimit = null, int? VideoMaxBytes = null, int? VideoMaxDurationSeconds = null,
    int? VideoGrantsPerHour = null,
    Money? DailyClassificationBudget = null, Money? MonthlyClassificationBudget = null)
{
    public string? Reason { get; init; } = TextNormalizer.Clean(Reason);
    public override string ToString() => nameof(UpdateHelpdeskSettingsRequest);
}
