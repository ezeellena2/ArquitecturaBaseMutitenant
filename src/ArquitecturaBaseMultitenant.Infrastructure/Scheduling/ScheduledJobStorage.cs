using Hangfire.PostgreSql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// El almacenamiento PostgreSQL de Hangfire de esta base, con los locks de sus trabajos recurrentes y el vencimiento de
/// las corridas fallidas: el filtro <see cref="SkipWhenRunningAttribute"/> lo recibe de Hangfire en su contexto, sin nada
/// estático (ADR 0076 §5 y §7).
/// </summary>
internal sealed class ScheduledJobStorage(
    IConnectionFactory connectionFactory,
    PostgreSqlStorageOptions options,
    ScheduledJobLocks locks,
    TimeSpan failedRetention) : PostgreSqlStorage(connectionFactory, options)
{
    internal ScheduledJobLocks Locks { get; } = locks;

    internal TimeSpan FailedRetention { get; } = failedRetention;
}
