namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Valores iniciales y rangos que puede elegir Plataforma para todos los canales de Soporte.</summary>
public static class HelpdeskSettingsLimits
{
    public const int DefaultRequestsPerHour = 10;
    public const int MinRequestsPerHour = 1;
    public const int MaxRequestsPerHour = 100;

    public const int VideoMegabyte = 1024 * 1024;
    public const int MaxVideoBytes = 100 * VideoMegabyte;
    public const int DefaultVideoMaxBytes = MaxVideoBytes;
    public const int VideoMinute = 60;
    public const int MaxVideoSeconds = 10 * VideoMinute;
    public const int DefaultVideoMaxDurationSeconds = 300;
    public const int DefaultVideoGrantsPerHour = 10;

    public const int DefaultCaptures = 5;
    public const int MinCaptures = 0;
    public const int MaxCaptures = 10;

    public const int DefaultCaptureMegabytes = 5;
    public const int MinCaptureMegabytes = 1;
    public const int MaxCaptureMegabytes = 10;

    public const int DefaultConfirmationDays = 7;
    public const int MinConfirmationDays = 1;
    public const int MaxConfirmationDays = 90;

    public const int DefaultDailyIncidentLimit = 20;
    public const int MinDailyIncidentLimit = 0;

    public const int DefaultClosedRetentionDays = 90;
    public const int MinClosedRetentionDays = 30;
    public const int MaxClosedRetentionDays = 365;

    public const int DefaultInactiveRetentionDays = 365;
    public const int MinInactiveRetentionDays = 180;
    public const int MaxInactiveRetentionDays = 730;
}
