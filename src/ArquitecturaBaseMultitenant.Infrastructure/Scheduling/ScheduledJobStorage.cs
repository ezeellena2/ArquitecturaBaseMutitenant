using Hangfire.PostgreSql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// El almacenamiento PostgreSQL de Hangfire de esta base, con los locks de sus trabajos recurrentes: el filtro
/// <see cref="SkipWhenRunningAttribute"/> lo recibe de Hangfire en su contexto, sin nada estático (ADR 0076 §5).
/// </summary>
internal sealed class ScheduledJobStorage(
    IConnectionFactory connectionFactory,
    PostgreSqlStorageOptions options,
    ScheduledJobLocks locks) : PostgreSqlStorage(connectionFactory, options)
{
    internal ScheduledJobLocks Locks { get; } = locks;
}
