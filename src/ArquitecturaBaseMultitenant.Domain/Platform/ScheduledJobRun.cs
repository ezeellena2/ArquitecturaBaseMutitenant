using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Platform;

/// <summary>Una ejecución del calendario global. El número asignado por la base también identifica la corrida en el historial y en los logs.</summary>
public sealed class ScheduledJobRun : IGrowsWithoutBound
{
    private ScheduledJobRun() { }

    public long Number { get; private set; }
    public string JobId { get; private set; } = null!;
    public JobRunOrigin Origin { get; private set; }
    public DateTime? RequestedAtUtc { get; private set; }
    public DateTime? StartedAtUtc { get; private set; }
    public DateTime? FinishedAtUtc { get; private set; }
    public JobRunOutcome Outcome { get; private set; }
    public JobRunReason? Reason { get; private set; }
    public int? FailedScopes { get; private set; }
    public bool HasPendingWork { get; private set; }
    public long? Affected { get; private set; }
    public Guid? SecurityEventId { get; private set; }

    public static ScheduledJobRun Start(long number, string jobId, DateTime startedAtUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        return new ScheduledJobRun
        {
            Number = number,
            JobId = jobId,
            Origin = JobRunOrigin.Scheduled,
            StartedAtUtc = startedAtUtc,
            Outcome = JobRunOutcome.Running,
        };
    }

    public void Finish(ScheduledJobResult result, DateTime finishedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (FinishedAtUtc is not null || StartedAtUtc is null) return;
        if (result.Outcome is not (JobRunOutcome.Completed or JobRunOutcome.Partial or JobRunOutcome.Skipped or JobRunOutcome.Failed)
            || result.FailedScopes < 0 || result.Affected < 0
            || (result.Outcome == JobRunOutcome.Completed && (result.FailedScopes > 0 || result.HasPendingWork)))
        {
            throw new ArgumentException("Invalid final result for a scheduled job.", nameof(result));
        }

        FinishedAtUtc = finishedAtUtc;
        Outcome = result.Outcome;
        Reason = result.Reason;
        FailedScopes = result.FailedScopes;
        HasPendingWork = result.HasPendingWork;
        Affected = result.Affected;
    }
}
