using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Una huella por ámbito. El diagnóstico no incluye la excepción, su mensaje ni los valores registrados.</summary>
public sealed partial class HelpdeskIncident : Entity, IGrowsWithoutBound
{
    private HelpdeskIncident() { }

    public Guid? OrganizationId { get; private set; }
    public string Fingerprint { get; private set; } = string.Empty;
    public string Reference { get; private set; } = string.Empty;
    public DateTime OccurredAtUtc { get; private set; }
    public DateTime LastChangedAtUtc { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public Guid? Resolution { get; private set; }
    public Guid? ReopenedResolution { get; private set; }
    public long Occurrences { get; private set; }
    public bool SummaryPending { get; private set; }
    public HelpdeskRequestStatus Status { get; private set; }
    public string Category { get; private set; } = string.Empty;
    public int EventId { get; private set; }
    public string? ExceptionType { get; private set; }

    public static HelpdeskIncident Create(Guid? organizationId, string fingerprint, DateTime occurredAtUtc,
        DateTime recordedAtUtc, string category, int eventId, string? exceptionType)
    {
        if (organizationId == Guid.Empty || string.IsNullOrWhiteSpace(fingerprint) || string.IsNullOrWhiteSpace(category)
            || occurredAtUtc.Kind != DateTimeKind.Utc || recordedAtUtc.Kind != DateTimeKind.Utc)
            throw new InvalidOperationException("Invalid incident source.");
        var row = new HelpdeskIncident
        {
            OrganizationId = organizationId,
            Fingerprint = fingerprint,
            OccurredAtUtc = occurredAtUtc,
            LastChangedAtUtc = recordedAtUtc,
            Occurrences = 1,
            SummaryPending = organizationId.HasValue,
            Status = HelpdeskRequestStatus.Received,
            Category = category,
            EventId = eventId,
            ExceptionType = exceptionType,
        };
        row.Reference = $"S-{row.Id:N}";
        return row;
    }

    public void Resolve(Guid resolution, DateTime closedAtUtc)
    {
        if (resolution == Guid.Empty || closedAtUtc.Kind != DateTimeKind.Utc)
            throw new InvalidOperationException("Invalid incident resolution.");
        closedAtUtc = StoredInstant.Truncate(closedAtUtc);
        if (Resolution == resolution || ReopenedResolution == resolution || closedAtUtc < OccurredAtUtc
            || closedAtUtc <= (LastResolutionAtUtc ?? ClosedAtUtc)) return;
        Resolution = resolution;
        ClosedAtUtc = LastResolutionAtUtc = closedAtUtc;
        if (closedAtUtc > LastChangedAtUtc) LastChangedAtUtc = closedAtUtc;
        ClearMessage();
        Status = HelpdeskRequestStatus.Resolved;
        SummaryPending = OrganizationId.HasValue;
        if (LastOccurrence() > closedAtUtc) Reopen(resolution);
    }

    public void MarkPublished() => SummaryPending = false;
    public void RequirePublication() => SummaryPending = OrganizationId.HasValue;

    public void Repeat(DateTime occurredAtUtc, DateTime recordedAtUtc, Guid? reopen)
    {
        if (occurredAtUtc.Kind != DateTimeKind.Utc || recordedAtUtc.Kind != DateTimeKind.Utc || Occurrences == long.MaxValue)
            throw new InvalidOperationException("Invalid incident occurrence.");
        if (reopen is { } episode)
        {
            if (episode != Resolution || episode == ReopenedResolution || ClosedAtUtc is not { } closed || occurredAtUtc <= closed)
                throw new InvalidOperationException("Unexpected incident resolution.");
            Reopen(episode);
        }
        Occurrences++;
        if (occurredAtUtc > LastOccurrence()) LastRepeatedAtUtc = StoredInstant.Truncate(occurredAtUtc);
        if (recordedAtUtc > LastChangedAtUtc) LastChangedAtUtc = recordedAtUtc;
    }

    private void Reopen(Guid episode)
    {
        ReopenedResolution = episode;
        LastResolutionAtUtc = ClosedAtUtc;
        ClosedAtUtc = null;
        Status = HelpdeskRequestStatus.InProgress;
        RequirePublication();
        PendingMessageId = Guid.CreateVersion7();
    }
}
