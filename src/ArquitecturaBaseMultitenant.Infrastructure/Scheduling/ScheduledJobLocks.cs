using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// El lock de cada trabajo recurrente mientras corre (ADR 0076 §5): un advisory lock de sesión de PostgreSQL sobre
/// <c>scheduled-job:&lt;id&gt;</c>, tomado sin esperar en una conexión propia y sin pool (<see cref="Persistence.DatabaseConnections.JobLocks"/>).
/// Dura lo que dure el trabajo, no vence y no ocupa el pool de Hangfire; si la copia se cae, la conexión se corta y
/// PostgreSQL lo suelta solo. Hay a lo sumo uno por worker de Hangfire en cada copia.
/// </summary>
internal sealed class ScheduledJobLocks(string connectionString)
{
    private const string TryLockSql = "SELECT pg_try_advisory_lock(hashtextextended(@key, 0))";

    /// <summary>El lock del trabajo, que se suelta al descartarlo; null si otra corrida lo tiene en cualquier copia.</summary>
    internal IDisposable? TryAcquire(string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        var connection = new NpgsqlConnection(connectionString);
        try
        {
            connection.Open();
            using var command = new NpgsqlCommand(TryLockSql, connection);
            command.Parameters.AddWithValue("key", LockKey(jobId));
            if (command.ExecuteScalar() is true)
            {
                return new Held(connection);
            }
        }
        catch
        {
            connection.Dispose();
            throw;
        }

        connection.Dispose();
        return null;
    }

    internal static string LockKey(string jobId) => "scheduled-job:" + jobId;

    // Sin pool, cerrar la conexión la cierra de verdad y PostgreSQL suelta el lock de sesión con ella.
    private sealed class Held(NpgsqlConnection connection) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                connection.Dispose();
            }
        }
    }
}
