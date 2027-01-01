using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Limits = ArquitecturaBaseMultitenant.Domain.Helpdesk.HelpdeskSettingsLimits;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Plataforma fija en una sola fila los topes de pedidos, capturas y conservación de Soporte.</summary>
public sealed class HelpdeskSettings : Entity, IGlobalSecurityAudited, IVersioned
{
    public const string SingletonIdValue = "00000000-0000-0000-0000-000000000020";
    public static readonly Guid SingletonId = new(SingletonIdValue);

    private HelpdeskSettings() : base(SingletonId) { }

    SecurityEventType IGlobalSecurityAudited.SecurityEventType => SecurityEventType.PlatformSettingsChanged;
    Guid? IGlobalSecurityAudited.SecurityEventTargetTenantId => null;

    public int RequestsPerHour { get; private set; } = Limits.DefaultRequestsPerHour;
    public int VideoMaxBytes { get; private set; } = Limits.DefaultVideoMaxBytes;
    public int VideoMaxDurationSeconds { get; private set; } = Limits.DefaultVideoMaxDurationSeconds;
    public int VideoGrantsPerHour { get; private set; } = Limits.DefaultVideoGrantsPerHour;
    public int MaxCaptures { get; private set; } = Limits.DefaultCaptures;
    public int MaxCaptureMegabytes { get; private set; } = Limits.DefaultCaptureMegabytes;
    public int ConfirmationDays { get; private set; } = Limits.DefaultConfirmationDays;
    public int DailyIncidentLimit { get; private set; } = Limits.DefaultDailyIncidentLimit;
    public int ClosedRetentionDays { get; private set; } = Limits.DefaultClosedRetentionDays;
    public int InactiveRetentionDays { get; private set; } = Limits.DefaultInactiveRetentionDays;
    public uint Version { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public Money? DailyClassificationBudget { get; private set; }
    public Money? MonthlyClassificationBudget { get; private set; }

    public static HelpdeskSettings Create() => new();

    public void SetClassificationBudgets(Money? daily, Money? monthly)
    {
        if (daily?.Amount < 0 || monthly?.Amount < 0 || daily is not null && monthly is not null && daily.Currency != monthly.Currency)
            throw new ArgumentException("Invalid classification budgets.");
        DailyClassificationBudget = daily is null ? null : new Money(daily.Amount, daily.Currency);
        MonthlyClassificationBudget = monthly is null ? null : new Money(monthly.Amount, monthly.Currency);
    }

    private static bool InvalidVideoLimits(int? videoMaxBytes, int? videoMaxDurationSeconds, int? videoGrantsPerHour) =>
        videoMaxBytes is < Limits.VideoMegabyte or > Limits.MaxVideoBytes
        || videoMaxBytes.GetValueOrDefault() % Limits.VideoMegabyte != 0
        || videoMaxDurationSeconds is < Limits.VideoMinute or > Limits.MaxVideoSeconds
        || videoMaxDurationSeconds.GetValueOrDefault() % Limits.VideoMinute != 0
        || videoGrantsPerHour is < Limits.MinRequestsPerHour or > Limits.MaxRequestsPerHour;

    public Result Update(int requestsPerHour, int maxCaptures, int maxCaptureMegabytes,
        int closedRetentionDays, int inactiveRetentionDays, int? confirmationDays = null, int? dailyIncidentLimit = null,
        int? videoMaxBytes = null, int? videoMaxDurationSeconds = null, int? videoGrantsPerHour = null)
    {
        if (requestsPerHour is < Limits.MinRequestsPerHour or > Limits.MaxRequestsPerHour
            || maxCaptures is < Limits.MinCaptures or > Limits.MaxCaptures
            || maxCaptureMegabytes is < Limits.MinCaptureMegabytes or > Limits.MaxCaptureMegabytes
            || closedRetentionDays is < Limits.MinClosedRetentionDays or > Limits.MaxClosedRetentionDays
            || inactiveRetentionDays is < Limits.MinInactiveRetentionDays or > Limits.MaxInactiveRetentionDays
            || confirmationDays is < Limits.MinConfirmationDays or > Limits.MaxConfirmationDays
            || dailyIncidentLimit is < Limits.MinDailyIncidentLimit
            || InvalidVideoLimits(videoMaxBytes, videoMaxDurationSeconds, videoGrantsPerHour)
            || inactiveRetentionDays < closedRetentionDays)
            return RequestErrors.InvalidRequest;

        RequestsPerHour = requestsPerHour;
        VideoMaxBytes = videoMaxBytes ?? VideoMaxBytes;
        VideoMaxDurationSeconds = videoMaxDurationSeconds ?? VideoMaxDurationSeconds;
        VideoGrantsPerHour = videoGrantsPerHour ?? VideoGrantsPerHour;
        MaxCaptures = maxCaptures;
        MaxCaptureMegabytes = maxCaptureMegabytes;
        ConfirmationDays = confirmationDays ?? ConfirmationDays;
        DailyIncidentLimit = dailyIncidentLimit ?? DailyIncidentLimit;
        ClosedRetentionDays = closedRetentionDays;
        InactiveRetentionDays = inactiveRetentionDays;
        return Result.Success();
    }
}
