namespace ArquitecturaBaseMultitenant.Domain.Settings;

/// <summary>Los cinco plazos configurables de la cola de salida (decisión 270, KAN-475).</summary>
public sealed record PlatformOutboxValidity(int BotAutoReplyMinutes, int ChatAndTemplatesHours, int BroadcastsHours,
    int AccountNoticesAndAlertsHours, int MandatoryLegalNoticesHours)
{
    public const int DefaultBotAutoReplyMinutes = 15;
    public const int DefaultStandardHours = 24;
    public const int DefaultMandatoryLegalNoticesHours = 72;
    public const int MinBotAutoReplyMinutes = 1;
    public const int MaxBotAutoReplyMinutes = 60;
    public const int MinStandardHours = 1;
    public const int MaxStandardHours = 72;
    public const int MinMandatoryLegalNoticesHours = 24;
    public const int MaxMandatoryLegalNoticesHours = 168;

    public bool IsValid() =>
        BotAutoReplyMinutes is >= MinBotAutoReplyMinutes and <= MaxBotAutoReplyMinutes
        && ChatAndTemplatesHours is >= MinStandardHours and <= MaxStandardHours
        && BroadcastsHours is >= MinStandardHours and <= MaxStandardHours
        && AccountNoticesAndAlertsHours is >= MinStandardHours and <= MaxStandardHours
        && MandatoryLegalNoticesHours is >= MinMandatoryLegalNoticesHours and <= MaxMandatoryLegalNoticesHours;
}
