using ArquitecturaBaseMultitenant.Application.Common.Text;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Los cinco topes se revisan juntos. El motivo solo viaja al evento del operador.</summary>
public sealed record UpdateHelpdeskSettingsRequest(int? RequestsPerHour, int? MaxCaptures, int? MaxCaptureMegabytes,
    int? ClosedRetentionDays, int? InactiveRetentionDays, uint? Version, string? Reason, int? ConfirmationDays = null)
{
    public string? Reason { get; init; } = TextNormalizer.Clean(Reason);
    public override string ToString() => nameof(UpdateHelpdeskSettingsRequest);
}
