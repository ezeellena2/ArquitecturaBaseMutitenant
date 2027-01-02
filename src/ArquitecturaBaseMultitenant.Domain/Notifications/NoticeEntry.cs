using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Notifications;

/// <summary>Novedad privada del período en que ocurrió el hecho. Las etiquetas no incluyen el contenido del recurso.</summary>
public sealed class NoticeEntry : Entity, ITenantOwned, IGrowsWithoutBound
{
    public const int MinRetentionDays = 30;
    public const int MaxRetentionDays = 365;

    private NoticeEntry() { }

    public Guid TenantId { get; private set; }
    public Guid MembershipPeriodId { get; private set; }
    public string Kind { get; private set; } = string.Empty;
    public Guid OccurrenceId { get; private set; }
    public Guid OriginId { get; private set; }
    public Guid SubjectId { get; private set; }
    public string Label { get; private set; } = string.Empty;
    public string SubjectLabel { get; private set; } = string.Empty;
    public DateTime OccurredAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public DateTime? ReadAtUtc { get; private set; }
    public DateTime? SavedAtUtc { get; private set; }

    public static NoticeEntry Create(Guid membershipPeriodId, string kind, Guid occurrenceId, Guid originId,
        Guid subjectId, DateTime occurredAtUtc, int retentionDays, string label, string subjectLabel)
    {
        if (membershipPeriodId == Guid.Empty || occurrenceId == Guid.Empty || originId == Guid.Empty || subjectId == Guid.Empty)
            throw new ArgumentException("The period, occurrence, origin and subject are required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(subjectLabel);
        if (kind.Contains(':') || kind.Any(char.IsWhiteSpace) || $"{kind}:{Guid.Empty:D}".Length > TextLimits.NotificationId)
            throw new ArgumentException("Invalid notification kind.", nameof(kind));
        if (occurredAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(occurredAtUtc));
        if (retentionDays is < MinRetentionDays or > MaxRetentionDays)
            throw new ArgumentOutOfRangeException(nameof(retentionDays));
        var start = StoredInstant.Truncate(occurredAtUtc);
        return new NoticeEntry
        {
            MembershipPeriodId = membershipPeriodId,
            Kind = kind,
            OccurrenceId = occurrenceId,
            OriginId = originId,
            SubjectId = subjectId,
            Label = label,
            SubjectLabel = subjectLabel,
            OccurredAtUtc = start,
            ExpiresAtUtc = start.AddDays(retentionDays),
        };
    }

    public bool MarkRead(DateTime nowUtc)
    {
        if (ReadAtUtc.HasValue || !IsLive(nowUtc)) return false;
        ReadAtUtc = StoredInstant.Truncate(nowUtc);
        return true;
    }

    public bool SetSaved(bool saved, DateTime nowUtc)
    {
        if (SavedAtUtc.HasValue == saved || !IsLive(nowUtc)) return false;
        SavedAtUtc = saved ? StoredInstant.Truncate(nowUtc) : null;
        return true;
    }

    private bool IsLive(DateTime nowUtc) =>
        nowUtc.Kind == DateTimeKind.Utc && nowUtc >= OccurredAtUtc && nowUtc < ExpiresAtUtc;
}
