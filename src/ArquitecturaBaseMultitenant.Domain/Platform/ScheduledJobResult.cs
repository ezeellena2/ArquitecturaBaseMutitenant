namespace ArquitecturaBaseMultitenant.Domain.Platform;

/// <summary>Resultado de la ejecución sin los datos de los afectados. Un conteo ausente se distingue de un cero medido.</summary>
public sealed record ScheduledJobResult(JobRunOutcome Outcome, JobRunReason? Reason = null,
    int? FailedScopes = null, bool HasPendingWork = false, long? Affected = null);

/// <summary>Estados persistidos de una corrida. Las demoras y las interrupciones en vivo se calculan al leer.</summary>
public enum JobRunOutcome
{
    Requested,
    Running,
    Completed,
    Partial,
    Skipped,
    Failed,
}
