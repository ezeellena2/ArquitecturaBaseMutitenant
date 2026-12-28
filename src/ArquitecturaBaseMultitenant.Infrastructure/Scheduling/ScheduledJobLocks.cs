using System.Collections.Concurrent;
using System.Data;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

/// <summary>
/// El lock de cada trabajo recurrente mientras corre (ADR 0076 §5): un advisory lock de sesión de PostgreSQL sobre
/// <c>scheduled-job:&lt;id&gt;</c>, tomado sin esperar en una conexión propia y sin pool (<see cref="Persistence.DatabaseConnections.JobLocks"/>).
/// Dura lo que dure el trabajo, no vence y no ocupa el pool de Hangfire; si la copia se cae o si la conexión del lock se
/// corta a mitad de la corrida, PostgreSQL lo suelta y el vigía de la sesión cancela de inmediato el token del trabajo en
/// curso para que no corran dos copias a la vez. Hay a lo sumo uno por worker de Hangfire en cada copia.
/// </summary>
internal sealed class ScheduledJobLocks(string connectionString, TimeSpan? watchInterval = null,
    ILogger<ScheduledJobLocks>? logger = null)
{
    private const string TryLockSql = "SELECT pg_try_advisory_lock(hashtextextended(@key, 0))";
    private const string PingSql = "SELECT 1";
    private static readonly TimeSpan DefaultWatchInterval = TimeSpan.FromSeconds(5);

    private readonly TimeSpan _watchInterval = watchInterval is { } custom && custom > TimeSpan.Zero
        ? custom
        : DefaultWatchInterval;
    private readonly ConcurrentDictionary<string, Held> _active = new(StringComparer.Ordinal);

    /// <summary>El lock del trabajo, que se suelta al descartarlo; null si otra corrida lo tiene en cualquier copia.</summary>
    internal IDisposable? TryAcquire(string jobId, bool recordOverlap = false)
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
                var held = new Held(this, jobId, connection, _watchInterval);
                _active[jobId] = held;
                held.StartWatch();
                return held;
            }

            if (recordOverlap) RecordOverlap(connection, jobId);
        }
        catch
        {
            connection.Dispose();
            throw;
        }

        connection.Dispose();
        return null;
    }

    // El filtro síncrono aún tiene esta conexión abierta y no hay un scope de ejecución para la corrida omitida.
    private void RecordOverlap(NpgsqlConnection connection, string jobId)
    {
        try
        {
            using var command = new NpgsqlCommand("""
                INSERT INTO platform."ScheduledJobRuns"
                    ("JobId", "Origin", "StartedAtUtc", "FinishedAtUtc", "Outcome", "Reason", "HasPendingWork")
                VALUES (@id, 'Scheduled', now(), now(), 'Skipped', 'AlreadyRunning', false)
                """, connection) { CommandTimeout = 3 };
            command.Parameters.AddWithValue("id", jobId);
            command.ExecuteNonQuery();
        }
        catch (Exception exception)
        {
            if (logger is not null) ExceptionLog.Write(logger, jobId, exception);
        }
    }

    /// <summary>Token que se cancela en cuanto la sesión PostgreSQL que sostiene el advisory lock se cierra o se corta.</summary>
    internal CancellationToken GetLeaseToken(string jobId) =>
        !string.IsNullOrWhiteSpace(jobId) && _active.TryGetValue(jobId, out var held)
            ? held.LeaseToken
            : CancellationToken.None;

    internal static string LockKey(string jobId) => "scheduled-job:" + jobId;

    private void RemoveActive(string jobId, Held held) =>
        ((ICollection<KeyValuePair<string, Held>>)_active).Remove(new KeyValuePair<string, Held>(jobId, held));

    // Sin pool, cerrar la conexión la cierra de verdad y PostgreSQL suelta el lock de sesión con ella.
    private sealed class Held : IDisposable
    {
        private readonly ScheduledJobLocks _owner;
        private readonly string _jobId;
        private readonly NpgsqlConnection _connection;
        private readonly TimeSpan _watchInterval;
        private readonly Lock _connectionGate = new();
        private readonly CancellationTokenSource _leaseLost = new();
        private readonly CancellationTokenSource _stopWatch = new();
        private Task? _watchTask;
        private int _released;

        internal Held(ScheduledJobLocks owner, string jobId, NpgsqlConnection connection, TimeSpan watchInterval)
        {
            _owner = owner;
            _jobId = jobId;
            _connection = connection;
            _watchInterval = watchInterval;
            _connection.StateChange += OnStateChange;
        }

        internal CancellationToken LeaseToken => _leaseLost.Token;

        internal void StartWatch()
        {
            _watchTask = Task.Run(WatchAsync);
        }

        private void OnStateChange(object sender, StateChangeEventArgs args)
        {
            if (Volatile.Read(ref _released) == 0
                && args.CurrentState is ConnectionState.Broken or ConnectionState.Closed)
            {
                SignalLeaseLost();
            }
        }

        private async Task WatchAsync()
        {
            try
            {
                while (!_stopWatch.IsCancellationRequested)
                {
                    await Task.Delay(_watchInterval, _stopWatch.Token).ConfigureAwait(false);
                    if (Volatile.Read(ref _released) != 0)
                    {
                        return;
                    }

                    if (!ProbeAlive())
                    {
                        SignalLeaseLost();
                        return;
                    }
                }
            }
            catch (OperationCanceledException) when (_stopWatch.IsCancellationRequested)
            {
            }
            catch
            {
                if (Volatile.Read(ref _released) == 0)
                {
                    SignalLeaseLost();
                }
            }
        }

        private bool ProbeAlive()
        {
            lock (_connectionGate)
            {
                if (Volatile.Read(ref _released) != 0)
                {
                    return true;
                }

                if (_connection.State != ConnectionState.Open)
                {
                    return false;
                }

                try
                {
                    using var ping = new NpgsqlCommand(PingSql, _connection) { CommandTimeout = 5 };
                    _ = ping.ExecuteScalar();
                    return true;
                }
                catch
                {
                    return Volatile.Read(ref _released) != 0;
                }
            }
        }

        private void SignalLeaseLost()
        {
            try
            {
                _leaseLost.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
            {
                return;
            }

            _owner.RemoveActive(_jobId, this);
            _connection.StateChange -= OnStateChange;
            _stopWatch.Cancel();

            lock (_connectionGate)
            {
                _connection.Dispose();
            }

            if (_watchTask is { } watch)
            {
                try
                {
                    watch.GetAwaiter().GetResult();
                }
                catch
                {
                }
            }

            _stopWatch.Dispose();
            _leaseLost.Dispose();
        }
    }
}
