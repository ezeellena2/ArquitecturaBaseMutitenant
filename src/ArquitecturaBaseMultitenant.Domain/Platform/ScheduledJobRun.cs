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

    /// <summary>Un «Correr ahora» aceptado. Queda abierto hasta que una corrida lo toma o se omite con su motivo.</summary>
    public static ScheduledJobRun Request(long number, string jobId, Guid securityEventId, DateTime requestedAtUtc)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(number);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        var run = new ScheduledJobRun { Number = number, JobId = jobId, Origin = JobRunOrigin.Manual, Outcome = JobRunOutcome.Requested };
        run.Renew(securityEventId, requestedAtUtc);
        return run;
    }

    /// <summary>Otro operador pidió lo mismo antes de que empezara: es la misma corrida, a nombre del último que la pidió.</summary>
    public void Renew(Guid securityEventId, DateTime requestedAtUtc)
    {
        if (securityEventId == Guid.Empty) throw new ArgumentException("The security event is required.", nameof(securityEventId));
        if (Outcome != JobRunOutcome.Requested) throw new InvalidOperationException("Only a pending request can be renewed.");
        SecurityEventId = securityEventId;
        RequestedAtUtc = requestedAtUtc;
    }

    public void Begin(DateTime startedAtUtc)
    {
        if (Outcome != JobRunOutcome.Requested) throw new InvalidOperationException("Only a pending request can begin.");
        StartedAtUtc = startedAtUtc;
        Outcome = JobRunOutcome.Running;
    }

    /// <summary>Una vuelta del calendario que no tocaba. Se anota para que se vea por qué no corrió.</summary>
    public static ScheduledJobRun Skip(long number, string jobId, JobRunReason reason, DateTime nowUtc)
    {
        var run = Start(number, jobId, nowUtc);
        run.Finish(new(JobRunOutcome.Skipped, reason), nowUtc);
        return run;
    }

    /// <summary>Cierra un pedido que no llegó a empezar.</summary>
    public void Discard(JobRunReason reason, DateTime nowUtc)
    {
        if (Outcome != JobRunOutcome.Requested) return;
        FinishedAtUtc = nowUtc;
        Outcome = JobRunOutcome.Skipped;
        Reason = reason;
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
