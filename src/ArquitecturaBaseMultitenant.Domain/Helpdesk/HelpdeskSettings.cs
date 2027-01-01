using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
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

    public static HelpdeskSettings Create() => new();

    public Result Update(int requestsPerHour, int maxCaptures, int maxCaptureMegabytes,
        int closedRetentionDays, int inactiveRetentionDays, int? confirmationDays = null, int? dailyIncidentLimit = null)
    {
        if (requestsPerHour is < Limits.MinRequestsPerHour or > Limits.MaxRequestsPerHour
            || maxCaptures is < Limits.MinCaptures or > Limits.MaxCaptures
            || maxCaptureMegabytes is < Limits.MinCaptureMegabytes or > Limits.MaxCaptureMegabytes
            || closedRetentionDays is < Limits.MinClosedRetentionDays or > Limits.MaxClosedRetentionDays
            || inactiveRetentionDays is < Limits.MinInactiveRetentionDays or > Limits.MaxInactiveRetentionDays
            || confirmationDays is < Limits.MinConfirmationDays or > Limits.MaxConfirmationDays
            || dailyIncidentLimit is < Limits.MinDailyIncidentLimit
            || inactiveRetentionDays < closedRetentionDays)
            return RequestErrors.InvalidRequest;

        RequestsPerHour = requestsPerHour;
        MaxCaptures = maxCaptures;
        MaxCaptureMegabytes = maxCaptureMegabytes;
        ConfirmationDays = confirmationDays ?? ConfirmationDays;
        DailyIncidentLimit = dailyIncidentLimit ?? DailyIncidentLimit;
        ClosedRetentionDays = closedRetentionDays;
        InactiveRetentionDays = inactiveRetentionDays;
        return Result.Success();
    }
}
