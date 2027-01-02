using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Orden, atención y plazos de las dos vistas de trabajos y del resumen de Inicio.</summary>
internal static class WorkStatePolicy
{
    public const int Limit = 1000;
    private static readonly TimeSpan LongRunning = TimeSpan.FromHours(1);
    private static readonly TimeSpan Late = TimeSpan.FromMinutes(10);

    public static WorkState Dispatch(string kind) => kind switch
    {
        "unpublished" or "unclaimed" or "interrupted" => WorkState.Late,
        "unreadable" or "exhausted" => WorkState.Failed,
        "uncertain" => WorkState.Review,
        "retrying" => WorkState.Retrying,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static int Severity(WorkState state) => state switch
    {
        WorkState.Review => 10,
        WorkState.Failed => 20,
        WorkState.Late => 30,
        WorkState.Partial => 40,
        WorkState.Skipped => 50,
        WorkState.Retrying or WorkState.Running => 60,
        WorkState.Requested => 70,
        WorkState.NoData => 80,
        _ => 90
    };

    public static int? Priority(WorkState state, DateTime? sinceUtc, DateTime nowUtc, bool noticed = false,
        JobRunReason? reason = null)
    {
        var attention = state switch
        {
            WorkState.Review or WorkState.Failed or WorkState.Late or WorkState.Partial => true,
            WorkState.Skipped => reason == JobRunReason.KeyRingMismatch,
            WorkState.Retrying or WorkState.Running => sinceUtc < nowUtc - LongRunning,
            _ => false
        };
        return attention ? Severity(state) - (noticed ? 100 : 0) : null;
    }

    public static JobAttentionFilter History(IEnumerable<ScheduledJobCalendarRow> calendar, DateTime nowUtc) =>
        new([.. Enum.GetValues<JobRunOutcome>().Where(outcome => Priority(Outcome(outcome), null, nowUtc) is not null)],
            [.. Enum.GetValues<JobRunReason>().Where(reason => Priority(WorkState.Skipped, null, nowUtc, reason: reason) is not null)],
            [.. calendar.Where(job => job.Locked).Select(job => job.Id)], nowUtc - LongRunning);

    public static WorkState Outcome(JobRunOutcome outcome) => outcome switch
    {
        JobRunOutcome.Requested => WorkState.Requested,
        JobRunOutcome.Running => WorkState.Running,
        JobRunOutcome.Completed => WorkState.Completed,
        JobRunOutcome.Partial => WorkState.Partial,
        JobRunOutcome.Skipped => WorkState.Skipped,
        JobRunOutcome.Failed => WorkState.Failed,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome))
    };

    public static bool IsLate(ScheduledJobCalendarRow job, DateTime nowUtc, bool unscheduled = false) =>
        (job.NextRunAtUtc is null && !unscheduled) || MissedStartUtc(job, nowUtc).HasValue;

    /// <summary>Un pedido a mano que nadie empezó a tiempo.</summary>
    public static bool IsForgotten(ScheduledJobRunRow? run, DateTime nowUtc) =>
        run is { Outcome: JobRunOutcome.Requested } && run.RequestedAtUtc < nowUtc - Late;

    // El calendario puede haber avanzado al próximo turno mientras el anterior todavía espera.
    public static DateTime? MissedStartUtc(ScheduledJobCalendarRow job, DateTime nowUtc) =>
        job.WaitingSinceUtc <= nowUtc - Late ? job.WaitingSinceUtc
        : job.NextRunAtUtc < nowUtc - Late ? job.NextRunAtUtc : null;

    public static ScheduledJobRunRow? VisibleRun(IEnumerable<ScheduledJobRunRow> runs)
    {
        var latest = runs.MaxBy(run => run.Number);
        if (latest?.Outcome != JobRunOutcome.Skipped) return latest;
        var previous = runs.Where(run => run.Outcome != JobRunOutcome.Skipped).MaxBy(run => run.Number);
        return previous?.Outcome is JobRunOutcome.Failed or JobRunOutcome.Running ? previous : latest;
    }
}
