using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>Balance de una pasada por lotes. Una falla y el corte por tiempo pueden coincidir.</summary>
internal sealed class CleanupProgress
{
    public int Failures { get; set; }

    public long Affected { get; set; }

    public bool StopFailed()
    {
        Failures++;
        return false;
    }

    public ScheduledJobResult Finish(bool completed) => Result(Failures, !completed, Affected);

    public static ScheduledJobResult Result(int failures, bool exhausted, long? affected, bool retained = false)
    {
        if (failures > 0) return new(JobRunOutcome.Partial, JobRunReason.ScopesFailed, failures, exhausted || retained, affected);
        if (exhausted) return new(JobRunOutcome.Partial, JobRunReason.TimeBudgetExhausted, HasPendingWork: true, Affected: affected);
        if (retained) return new(JobRunOutcome.Partial, HasPendingWork: true, Affected: affected);
        return new(JobRunOutcome.Completed, Affected: affected);
    }
}
