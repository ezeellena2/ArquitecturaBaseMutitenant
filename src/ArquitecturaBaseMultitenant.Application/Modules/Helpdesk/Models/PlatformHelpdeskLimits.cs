namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Los topes con los nombres de los campos de <c>helpdesk.settings.edit@1</c>.</summary>
internal sealed record PlatformHelpdeskLimits(int RequestsPerHour, int DailyIncidentLimit, int MaxCaptures, int MaxCaptureMegabytes,
    int VideoMaxMegabytes, int VideoMaxMinutes, int VideoGrantsPerHour, int ConfirmationDays, int ClosedRetentionDays,
    int InactiveRetentionDays, uint Version);
