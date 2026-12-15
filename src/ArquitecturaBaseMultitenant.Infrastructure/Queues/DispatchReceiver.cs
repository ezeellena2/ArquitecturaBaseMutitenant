using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Receptor pasivo de M1. Del broker solo se acepta la referencia al evento de la base asignada.
/// Una entrega nunca autoriza a repetir el efecto de una reserva vencida (ADR 0083).
/// </summary>
internal sealed class DispatchReceiver(
    NpgsqlDataSource database, DispatchMessageReader reader, QueuedMessageRunner runner,
    TimeProvider clock, IOptions<QueueOptions> options)
{
    private static readonly DispatchDecision Reject = new(DispatchAction.Reject);
    private static readonly DispatchDecision Ack = new(DispatchAction.Ack);

    internal async Task<DispatchDecision> ReceiveAsync(
        string origin, Guid lineage, string queue, Guid eventId, string contract, CancellationToken ct)
    {
        var delivery = new Delivery(origin, lineage, eventId, queue, contract);
        var (decision, claim) = await ClaimAsync(delivery, ct);
        if (claim is null) return decision;

        // La conexión y el bloqueo del reclamo ya se liberaron. Un corte aquí deja una reserva recuperable.
        var outcome = await ExecuteAsync(claim, ct);
        await using var close = database.CreateCommand("""
            UPDATE dispatch.dispatch_effects AS f
            SET status=$6, attempts=f.attempts+$7, attempt_token=NULL, lease_expires_at=NULL,
                not_before=$8, resolved_at=CASE WHEN $6 IN ('done','failed') THEN $9 END
            FROM dispatch.dispatch_events AS e JOIN dispatch.dispatch_owner AS o USING (origin)
            WHERE e.origin=$1 AND o.lineage_id=$2 AND e.event_id=$3 AND e.queue=$4 AND e.contract=$5
              AND e.origin=f.origin AND e.effect_key=f.effect_key AND e.revision=f.revision
              AND e.tenant_id IS NOT DISTINCT FROM f.tenant_id AND f.status='sending' AND f.attempt_token=$10
            """);
        delivery.Bind(close);
        close.Parameters.AddWithValue(outcome.Status);
        close.Parameters.AddWithValue(outcome.Attempted ? 1 : 0);
        close.Parameters.AddWithValue(NpgsqlDbType.TimestampTz, (object?)outcome.Decision.RetryAt ?? DBNull.Value);
        close.Parameters.AddWithValue(clock.GetUtcNow());
        close.Parameters.AddWithValue(claim.Token);
        return await close.ExecuteNonQueryAsync(ct) == 1 ? outcome.Decision : Reject;
    }

    private async Task<Outcome> ExecuteAsync(Claim claim, CancellationToken ct)
    {
        var definition = claim.Definition;
        if (!await runner.CanDispatchAsync(definition, ct))
        {
            return new("ready", false, new(DispatchAction.Defer, clock.GetUtcNow().AddSeconds(options.Value.KeyRingRetrySeconds)));
        }

        using var timeout = new CancellationTokenSource(definition.EffectiveExecutionTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        // El tipo se obtiene exclusivamente del catálogo local, nunca de la cabecera AMQP.
        var adapter = (IInvocation)Activator.CreateInstance(typeof(Invocation<>).MakeGenericType(definition.MessageType))!;
        try
        {
            var failure = await adapter.RunAsync(runner, claim, linked.Token);
            if (failure is null) return new("done", true, Ack);
            if (failure.GiveUpFailed) return new("review", true, Reject);
            if (claim.Attempt > definition.RetryDelays.Count) return new("failed", true, Reject);

            var delay = definition.RetryDelays[claim.Attempt - 1];
            var jitter = TimeSpan.FromMilliseconds(Math.Floor(delay.TotalMilliseconds * QueuedMessageRetryPolicy.RetryJitter * Random.Shared.NextDouble()));
            return new("ready", true, new(DispatchAction.Defer, clock.GetUtcNow() + delay + jitter));
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            return new("review", true, Reject);
        }
    }

    private async Task<(DispatchDecision Decision, Claim? Claim)> ClaimAsync(Delivery delivery, CancellationToken ct)
    {
        await using var connection = await database.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        var result = await ReserveAsync(connection, tx, delivery, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private async Task<(DispatchDecision, Claim?)> ReserveAsync(
        NpgsqlConnection connection, NpgsqlTransaction tx, Delivery delivery, CancellationToken ct)
    {
        await using var open = new NpgsqlCommand("""
            WITH source AS MATERIALIZED (
                SELECT e.* FROM dispatch.dispatch_events e JOIN dispatch.dispatch_owner o USING (origin)
                WHERE e.origin=$1 AND o.lineage_id=$2 AND e.event_id=$3 AND e.queue=$4 AND e.contract=$5
                  AND NOT e.quarantined AND NOT EXISTS (
                    SELECT 1 FROM dispatch.dispatch_effects prior
                    WHERE prior.origin=e.origin AND prior.effect_key=e.effect_key
                      AND prior.tenant_id IS DISTINCT FROM e.tenant_id)
                  AND NOT EXISTS (
                    SELECT 1 FROM dispatch.dispatch_events other
                    WHERE other.origin=e.origin AND other.effect_key=e.effect_key
                      AND other.tenant_id IS DISTINCT FROM e.tenant_id)
                FOR SHARE OF o,e
            ), locked AS (
                INSERT INTO dispatch.dispatch_effects AS f(origin,effect_key,revision,tenant_id)
                SELECT origin,effect_key,revision,tenant_id FROM source
                ON CONFLICT (origin,effect_key,revision) DO UPDATE SET status=f.status
                WHERE f.tenant_id IS NOT DISTINCT FROM excluded.tenant_id
                RETURNING status,attempts,lease_expires_at,not_before,first_unknown_at
            )
            SELECT e.effect_key,e.revision,e.contract_version,e.tenant_id,e.payload,e.delivery_at,
                   f.status,f.attempts,f.lease_expires_at,f.not_before,f.first_unknown_at,
                   EXISTS (SELECT 1 FROM dispatch.dispatch_events newer WHERE newer.origin=e.origin
                           AND newer.effect_key=e.effect_key AND newer.revision>e.revision)
            FROM source e CROSS JOIN locked f
            """, connection, tx);
        delivery.Bind(open);
        Guid key;
        int revision;
        int attempts;
        DispatchReadResult body;
        DateTimeOffset? firstUnknown;
        bool expired;
        bool superseded;
        await using (var row = await open.ExecuteReaderAsync(ct))
        {
            if (!await row.ReadAsync(ct)) return (Reject, null);
            if (row.GetString(6) is "done" or "failed" or "review") return (Ack, null);
            var now = clock.GetUtcNow();
            if (At(row, 8) is { } until && until > now) return (new(DispatchAction.Defer, until), null);
            expired = row.GetString(6) == "sending";
            superseded = !expired && row.GetBoolean(11);
            if (!expired && !superseded && At(row, 5) is { } planned && planned > now)
                return (new(DispatchAction.Defer, planned), null);
            if (!expired && !superseded && At(row, 9) is { } due && due > now)
                return (new(DispatchAction.Defer, due), null);

            key = row.GetGuid(0);
            revision = row.GetInt32(1);
            attempts = row.GetInt32(7);
            firstUnknown = At(row, 10);
            body = reader.Read(delivery.Contract, row.GetInt32(2), delivery.Queue,
                row.IsDBNull(3) ? null : row.GetGuid(3), row.GetFieldValue<byte[]>(4));
        }

        await using var update = new NpgsqlCommand("""
            UPDATE dispatch.dispatch_effects
            SET status=$4, attempt_token=$5, lease_expires_at=$6, not_before=$7, first_unknown_at=$8,
                resolved_at=CASE WHEN $4 IN ('done','failed') THEN $9 END
            WHERE origin=$1 AND effect_key=$2 AND revision=$3
            """, connection, tx);
        var current = clock.GetUtcNow();
        var status = "review";
        Claim? claim = null;
        DateTimeOffset? wake = null;
        DateTimeOffset? expires = null;
        if (superseded) status = "done";
        else if (!expired && body is { Status: DispatchReadStatus.Ready, Definition: { } definition, Message: { } message })
        {
            status = "sending";
            claim = new(Guid.NewGuid(), message, definition, checked(attempts + 1));
            expires = current + definition.EffectiveExecutionTimeout;
        }
        else if (!expired && body.Status == DispatchReadStatus.Unknown)
        {
            firstUnknown ??= current;
            var deadline = firstUnknown.Value.AddSeconds(options.Value.UnknownMessageMaxAgeSeconds);
            status = "failed";
            if (current < deadline)
            {
                status = "ready";
                var retry = current.AddSeconds(options.Value.UnknownMessageRetrySeconds);
                wake = retry < deadline ? retry : deadline;
            }
        }

        update.Parameters.AddWithValue(delivery.Origin);
        update.Parameters.AddWithValue(key);
        update.Parameters.AddWithValue(revision);
        update.Parameters.AddWithValue(status);
        update.Parameters.AddWithValue(NpgsqlDbType.Uuid, (object?)claim?.Token ?? DBNull.Value);
        update.Parameters.AddWithValue(NpgsqlDbType.TimestampTz, (object?)expires ?? DBNull.Value);
        update.Parameters.AddWithValue(NpgsqlDbType.TimestampTz, (object?)wake ?? DBNull.Value);
        update.Parameters.AddWithValue(NpgsqlDbType.TimestampTz, (object?)firstUnknown ?? DBNull.Value);
        update.Parameters.AddWithValue(current);
        if (await update.ExecuteNonQueryAsync(ct) != 1) throw new InvalidOperationException("Dispatch claim lost.");
        if (superseded) return (Ack, null);
        return (wake.HasValue ? new(DispatchAction.Defer, wake) : Reject, claim);
    }

    private static DateTimeOffset? At(NpgsqlDataReader row, int index) =>
        row.IsDBNull(index) ? null : row.GetFieldValue<DateTimeOffset>(index);

    private sealed record Delivery(string Origin, Guid Lineage, Guid Id, string Queue, string Contract)
    {
        internal void Bind(NpgsqlCommand command)
        {
            command.Parameters.AddWithValue(Origin);
            command.Parameters.AddWithValue(Lineage);
            command.Parameters.AddWithValue(Id);
            command.Parameters.AddWithValue(Queue);
            command.Parameters.AddWithValue(Contract);
        }
    }

    private sealed record Outcome(string Status, bool Attempted, DispatchDecision Decision);
    private sealed record Claim(Guid Token, IQueuedMessage Message, QueuedMessageDefinition Definition, int Attempt);

    private interface IInvocation
    {
        Task<QueuedMessageRunner.AttemptFailure?> RunAsync(QueuedMessageRunner runner, Claim claim, CancellationToken ct);
    }

    private sealed class Invocation<TMessage> : IInvocation where TMessage : class, IQueuedMessage
    {
        public Task<QueuedMessageRunner.AttemptFailure?> RunAsync(QueuedMessageRunner runner, Claim claim, CancellationToken ct) =>
            runner.RunAttemptAsync((TMessage)claim.Message, claim.Definition, claim.Attempt, ct);
    }
}
