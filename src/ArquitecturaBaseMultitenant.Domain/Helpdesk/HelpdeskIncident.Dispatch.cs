using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Reserva breve de una conciliación y salida estable por cierre, incluso si cambia la copia.</summary>
public sealed partial class HelpdeskIncident
{
    public DateTime? LastRepeatedAtUtc { get; private set; }
    public DateTime? LastResolutionAtUtc { get; private set; }
    public string? JiraId { get; private set; }
    public Guid? AttemptId { get; private set; }
    public DateTime? ClaimedUntilUtc { get; private set; }
    public DateTime? UnverifiedSinceUtc { get; private set; }
    public DateTime? CreationStartedAtUtc { get; private set; }
    public DateTime? ReopenStartedAtUtc { get; private set; }
    public Guid? PendingMessageId { get; private set; }
    public DateTime? CommentStartedAtUtc { get; private set; }

    /// <summary>Último cambio que informó la búsqueda diaria de Jira. No acredita que ya se haya leído.</summary>
    public DateTime? JiraUpdatedAtUtc { get; private set; }

    public DateTime LastOccurrence() => LastRepeatedAtUtc ?? OccurredAtUtc;

    public bool Claim(DateTime nowUtc, TimeSpan duration)
    {
        if (nowUtc.Kind != DateTimeKind.Utc || ClaimedUntilUtc > nowUtc
            || duration <= TimeSpan.Zero) return false;
        AttemptId = Guid.CreateVersion7();
        UnverifiedSinceUtc ??= StoredInstant.Truncate(nowUtc);
        ClaimedUntilUtc = StoredInstant.Truncate(nowUtc.Add(duration));
        return true;
    }

    /// <summary>Deja pendiente una sola relectura por cambio informado. Hasta hacerla, la falla cerrada no se borra.</summary>
    public bool RequireReading(DateTime jiraUpdatedAtUtc, DateTime nowUtc)
    {
        // Una lectura en curso pudo empezar antes del cambio: lo vuelve a informar la búsqueda siguiente.
        var reported = StoredInstant.Truncate(jiraUpdatedAtUtc);
        if (JiraId is null || jiraUpdatedAtUtc.Kind != DateTimeKind.Utc || nowUtc.Kind != DateTimeKind.Utc
            || ClaimedUntilUtc > nowUtc || JiraUpdatedAtUtc >= reported) return false;
        JiraUpdatedAtUtc = reported;
        UnverifiedSinceUtc ??= StoredInstant.Truncate(nowUtc);
        return true;
    }

    public bool Holds(Guid attemptId, DateTime nowUtc) =>
        nowUtc.Kind == DateTimeKind.Utc && AttemptId == attemptId && ClaimedUntilUtc > nowUtc;

    public bool BeginCreate(Guid attemptId, DateTime nowUtc)
    {
        if (OrganizationId == Guid.Empty || JiraId is not null || CreationStartedAtUtc.HasValue || !Holds(attemptId, nowUtc))
            return false;
        CreationStartedAtUtc = StoredInstant.Truncate(nowUtc);
        return true;
    }

    public bool Observe(Guid attemptId, string jiraId, Guid? resolution, DateTime? closedAtUtc, DateTime nowUtc)
    {
        if (!Holds(attemptId, nowUtc) || string.IsNullOrWhiteSpace(jiraId) || JiraId is not null && JiraId != jiraId
            || resolution.HasValue != closedAtUtc.HasValue || resolution == Guid.Empty
            || closedAtUtc is { Kind: not DateTimeKind.Utc } || closedAtUtc < OccurredAtUtc
            || closedAtUtc > nowUtc || closedAtUtc < LastResolutionAtUtc
            || closedAtUtc == LastResolutionAtUtc && resolution != Resolution && resolution.HasValue) return false;
        JiraId = jiraId;
        UnverifiedSinceUtc = null;
        if (resolution is { } id && closedAtUtc is { } closed) Resolve(id, closed);
        else if (ClosedAtUtc.HasValue)
        {
            LastResolutionAtUtc = ClosedAtUtc;
            ClosedAtUtc = null;
            Status = HelpdeskRequestStatus.InProgress;
            RequirePublication();
        }
        if (PendingMessageId is null) Release();
        return true;
    }

    public bool BeginReopen(Guid attemptId, Guid messageId, DateTime nowUtc)
    {
        if (!MaySend(attemptId, messageId, nowUtc) || ReopenStartedAtUtc.HasValue) return false;
        ReopenStartedAtUtc = StoredInstant.Truncate(nowUtc);
        return true;
    }

    private bool MaySend(Guid attemptId, Guid messageId, DateTime nowUtc) =>
        Holds(attemptId, nowUtc) && JiraId is not null && PendingMessageId == messageId
        && !UnverifiedSinceUtc.HasValue && !CommentStartedAtUtc.HasValue;

    public bool BeginComment(Guid attemptId, Guid messageId, DateTime nowUtc)
    {
        if (!MaySend(attemptId, messageId, nowUtc)) return false;
        CommentStartedAtUtc = StoredInstant.Truncate(nowUtc);
        return true;
    }

    public void Finish(Guid attemptId, Guid? messageId, bool confirmed, DateTime nowUtc)
    {
        if (!Holds(attemptId, nowUtc)) return;
        if (confirmed && messageId == PendingMessageId && CommentStartedAtUtc.HasValue) ClearMessage();
        Release();
    }

    private void Release()
    {
        AttemptId = null;
        ClaimedUntilUtc = null;
    }

    private void ClearMessage()
    {
        PendingMessageId = null;
        ReopenStartedAtUtc = null;
        CommentStartedAtUtc = null;
    }
}
