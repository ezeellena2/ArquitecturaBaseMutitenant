using Npgsql;
using NpgsqlTypes;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Publica un origen. La sesión directa escucha avisos y toma el turno por página, sin abrir una transacción
/// mientras espera a RabbitMQ. Se inicia solo en las copias habilitadas.
/// </summary>
internal sealed class DispatchPublisher(string database, string origin, ConnectionFactory factory, TimeProvider clock,
    DispatchMetrics metrics, LocalQueueCutover? cutover = null, RabbitMqHealthCheck? health = null)
{
    private readonly record struct Lease(Guid Lineage, long Generation);
    private readonly record struct Pending(Guid Id, string Contract, string Queue, DateTimeOffset? Due, Guid FairnessKey);

    public async Task RunAsync(CancellationToken ct)
    {
        if (factory.AutomaticRecoveryEnabled) throw new InvalidOperationException("Use explicit channel recovery.");
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await ListenAsync(ct);
                    metrics.Superseded.Add(1);
                }
                catch (Exception failure) when (IsDisconnect(failure))
                {
                    metrics.Offline.Add(1);
                }
                await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(250, 750)), clock, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
    }

    internal static bool IsDisconnect(Exception failure) => failure is NpgsqlException { IsTransient: true }
        or PostgresException { SqlState: "57P01" }
        or BrokerUnreachableException or OperationInterruptedException or IOException or TimeoutException;

    private async Task ListenAsync(CancellationToken ct)
    {
        var settings = new NpgsqlConnectionStringBuilder(database)
        {
            Pooling = false,
            TcpKeepAlive = true,
            TcpKeepAliveTime = 30,
            TcpKeepAliveInterval = 10,
            ApplicationName = "dispatch-listener"
        };
        // Durante WaitAsync Npgsql envía Sync (protocolo), sin ejecutar SELECT para detectar trabajo.
        if (settings.KeepAlive == 0) settings.KeepAlive = 30;
        await using var db = new NpgsqlConnection(settings.ConnectionString);
        await db.OpenAsync(ct);
        if (cutover is not null) await cutover.ProtectAsync(db, ct);
        // La recuperación administrativa requiere que hasta las copias ociosas estén detenidas.
        await LockAsync(db, "SELECT pg_advisory_lock_shared(hashtextextended('dispatch-online:' || $1::text,0))", ct);
        var notified = false;
        db.Notification += (_, _) => { notified = true; metrics.Signals.Add(1); };
        await using (var listen = new NpgsqlCommand("LISTEN dispatch_ready", db))
            await listen.ExecuteNonQueryAsync(ct);
        await using var sender = new Sender(factory, clock, metrics, health);
        Guid? cursor = null;
        while (!ct.IsCancellationRequested)
        {
            // Npgsql también procesa los avisos dentro de cualquier consulta. Recordarlos evita perder
            // una inserción posterior al snapshot de selección mientras se calcula la próxima espera.
            notified = false;
            var delay = await NextWorkAsync(db, ct);
            if (delay is null || delay > TimeSpan.Zero)
            {
                if (notified) continue;
                if (delay is null) await db.WaitAsync(ct);
                else
                    await db.WaitAsync((int)Math.Clamp(Math.Ceiling(delay.Value.TotalMilliseconds), 1, int.MaxValue), ct);
                continue;
            }
            // Ni la reconexión AMQP ni la espera del próximo aviso retienen el turno.
            await sender.ConnectAsync(ct);
            await LockAsync(db, "SELECT pg_advisory_lock(hashtextextended('dispatch:' || $1::text,0))", ct);
            // Leer en una sentencia nueva. Otra réplica pudo confirmar toda la página durante la espera.
            var batch = await SelectAsync(db, cursor, ct);
            if (batch.Count > 0)
            {
                var lease = await TakeAsync(db, ct);
                metrics.Owners.Add(1);
                var states = await sender.SendAsync(batch, lease.Lineage, ct);
                if (states.Length == 0) return;
                cursor = batch[states.Length - 1].FairnessKey;
                using var drain = ct.IsCancellationRequested ? new CancellationTokenSource(TimeSpan.FromSeconds(5), clock) : null;
                if (!await SaveAsync(db, lease, batch, states, drain?.Token ?? ct)) return;
            }
            // Al salir por error o cancelación el cierre físico de la sesión libera ambos bloqueos.
            if (ct.IsCancellationRequested) return;
            await LockAsync(db, "SELECT pg_advisory_unlock(hashtextextended('dispatch:' || $1::text,0))", ct);
        }
    }

    private async Task LockAsync(NpgsqlConnection db, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, db) { CommandTimeout = 0 };
        command.Parameters.AddWithValue(origin);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<Lease> TakeAsync(NpgsqlConnection db, CancellationToken ct)
    {
        await using var claim = new NpgsqlCommand(DispatchSql.TakeOwnership, db);
        claim.Parameters.AddWithValue(origin);
        await using var row = await claim.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) throw new InvalidOperationException("Missing dispatch origin.");
        return new Lease(row.GetGuid(0), row.GetInt64(1));
    }

    private async Task<List<Pending>> SelectAsync(NpgsqlConnection db, Guid? cursor, CancellationToken ct)
    {
        await using var select = new NpgsqlCommand(DispatchSql.SelectPage, db);
        select.Parameters.AddWithValue(origin);
        select.Parameters.AddWithValue(NpgsqlDbType.Uuid, (object?)cursor ?? DBNull.Value);
        select.Parameters.AddWithValue(64);
        metrics.Selected.Add(1);
        await using var reader = await select.ExecuteReaderAsync(ct);
        var batch = new List<Pending>();
        while (await reader.ReadAsync(ct))
        {
            batch.Add(new Pending(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3), reader.GetGuid(4)));
        }
        return batch;
    }

    private async Task<TimeSpan?> NextWorkAsync(NpgsqlConnection db, CancellationToken ct)
    {
        await using var alarm = new NpgsqlCommand(DispatchSql.NextWork, db);
        alarm.Parameters.AddWithValue(origin);
        return await alarm.ExecuteScalarAsync(ct) as TimeSpan?;
    }

    private async Task<bool> SaveAsync(NpgsqlConnection db, Lease lease, List<Pending> batch, string[] states, CancellationToken ct)
    {
        await using var save = new NpgsqlCommand(DispatchSql.Save, db);
        save.Parameters.AddWithValue(origin);
        save.Parameters.AddWithValue(lease.Lineage);
        save.Parameters.AddWithValue(lease.Generation);
        var ids = batch.Take(states.Length).Select(item => item.Id).ToArray();
        save.Parameters.AddWithValue(ids);
        save.Parameters.AddWithValue(states);
        var updated = new HashSet<Guid>();
        await using (var rows = await save.ExecuteReaderAsync(ct))
            while (await rows.ReadAsync(ct)) updated.Add(rows.GetGuid(0));
        if (updated.SetEquals(ids)) return true;

        // Un cierre concurrente deja menos filas actualizadas sin invalidar al dueño del resto.
        await using var check = new NpgsqlCommand("""
            SELECT EXISTS(SELECT FROM dispatch.dispatch_owner WHERE origin=$1 AND lineage_id=$2 AND generation=$3)
            """, db);
        check.Parameters.AddWithValue(origin);
        check.Parameters.AddWithValue(lease.Lineage);
        check.Parameters.AddWithValue(lease.Generation);
        return await check.ExecuteScalarAsync(ct) is true;
    }

    private sealed class Sender(ConnectionFactory broker, TimeProvider clock, DispatchMetrics metrics,
        RabbitMqHealthCheck? health) : IAsyncDisposable
    {
        private IConnection? _connection;
        private IChannel? _channel;
        private bool _reset;

        internal async Task<string[]> SendAsync(List<Pending> batch, Guid lineage, CancellationToken ct)
        {
            var states = new string[batch.Count];
            for (var index = 0; index < batch.Count; index++)
            {
                if (ct.IsCancellationRequested) return states[..index];
                var item = batch[index];
                var wire = new DispatchWire(item.Id, lineage, item.Contract, item.Queue);
                if (!wire.IsValid)
                {
                    states[index] = "invalid";
                    metrics.Invalid.Add(1);
                    continue;
                }

                // Nunca esperar una reconexión con resultados sin guardar. El resto sigue intacto en el outbox.
                var channel = _channel;
                if (_reset || channel is not { IsOpen: true }) return states[..index];
                try
                {
                    // delivery_at es el mínimo de entrega. El consumidor controla la vigencia de negocio.
                    await wire.PublishAsync(channel, item.Due > clock.GetUtcNow() ? item.Due : null, ct);
                    metrics.Confirmed.Add(1);
                    states[index] = "ok";
                }
                catch (Exception failure) when (failure is PublishException or OperationCanceledException || IsDisconnect(failure))
                {
                    if (ct.IsCancellationRequested) return states[..index];
                    // Un retorno obligatorio, rechazo o corte no demuestran un contrato roto.
                    states[index] = "retry";
                    metrics.Retry.Add(1);
                    if (failure is not PublishException)
                    {
                        _reset = true;
                        return states[..(index + 1)];
                    }
                }
            }

            return states;
        }

        internal async Task ConnectAsync(CancellationToken ct)
        {
            var retries = 0;
            while (_reset || _channel is not { IsOpen: true })
            {
                ct.ThrowIfCancellationRequested();
                await DisposeAsync();
                _reset = false;
                try
                {
                    _connection = await broker.CreateConnectionAsync(ct);
                    DispatchWire.CheckBroker(_connection);
                    _channel = await _connection.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
                    health?.ObservePublisher(_channel);
                }
                catch (Exception failure) when (IsDisconnect(failure))
                {
                    metrics.Offline.Add(1);
                    var limit = 500 << Math.Min(retries++, 5);
                    await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(limit / 2, limit)), clock, ct);
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            health?.ObservePublisher(null);
            var channel = _channel;
            var connection = _connection;
            _channel = null;
            _connection = null;
            try
            {
                if (channel is not null) await channel.DisposeAsync();
            }
            finally
            {
                if (connection is not null) await connection.DisposeAsync();
            }
        }
    }
}
