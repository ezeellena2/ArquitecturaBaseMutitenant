using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Common;

/// <summary>Errores de autoría y lectura de propuestas que comparten los puertos del núcleo y sus implementaciones.</summary>
public static class StructuredAuthoringErrors
{
    public const string AttachmentNotFoundCode = "Assistant.Attachment.NotFound";
    public const string SettingsNotConfiguredCode = "Assistant.Settings.NotConfigured";
    public const string LimitDailyReachedCode = "Assistant.Limit.DailyReached";
    public const string LimitMonthlyReachedCode = "Assistant.Limit.MonthlyReached";
    public const string TurnNotFoundCode = "Assistant.Turn.NotFound";
    public const string ProposalNotFoundCode = "Assistant.Proposal.NotFound";
    public const string ProposalUnavailableCode = "Assistant.Proposal.Unavailable";

    public static Error SettingsNotConfigured { get; } = Error.Validation(SettingsNotConfiguredCode, "The assistant is not configured yet.");
    public static Error ProposalNotFound { get; } = Error.NotFound(ProposalNotFoundCode, "Proposal not found.");

    public static Error ProposalUnavailable(string state, string? reason) => Error.Conflict(ProposalUnavailableCode, "The proposal is no longer available.",
        new Dictionary<string, object?> { ["state"] = state, ["reason"] = reason });
}
