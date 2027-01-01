namespace ArquitecturaBaseMultitenant.Domain.Settings;

/// <summary>Plazos configurables de Plataforma que se sellan al perder el último derecho de uso.</summary>
public sealed record ModuleRetentionPeriods(int RetentionDays, int NoticeDays)
{
    public const int MinRetentionDays = 30;
    public const int MaxRetentionDays = 365;
    public const int MinNoticeDays = 1;
    public const int MaxNoticeDays = 30;
    public static ModuleRetentionPeriods Default { get; } = new(90, 7);

    public bool IsValid => RetentionDays is >= MinRetentionDays and <= MaxRetentionDays
        && NoticeDays is >= MinNoticeDays and <= MaxNoticeDays;
}
