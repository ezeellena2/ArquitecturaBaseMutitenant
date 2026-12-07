namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// Excepción saneada que se propaga a Hangfire cuando un <see cref="IScheduledJob"/> falla: lleva únicamente el id del
/// trabajo y el tipo CLR de la excepción original, nunca su mensaje ni <see cref="Exception.InnerException"/>, para que
/// las tablas de <c>hangfire</c> y el tablero no guarden datos personales de proveedores externos (ADR 0076 §4 y §5).
/// </summary>
public sealed class ScheduledJobFailedException : Exception
{
    public ScheduledJobFailedException()
    {
    }

    public ScheduledJobFailedException(string message)
        : base(message)
    {
    }

    public ScheduledJobFailedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ScheduledJobFailedException(string jobId, string exceptionType)
        : base($"Scheduled job '{jobId}' failed with {exceptionType}.")
    {
        JobId = jobId;
        ExceptionType = exceptionType;
    }

    public string? JobId { get; }

    public string? ExceptionType { get; }
}
