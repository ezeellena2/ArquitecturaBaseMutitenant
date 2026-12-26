using System.Diagnostics;
using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Receptor de entregas. Del broker solo se acepta la referencia al evento de la base asignada.
/// Solo se repiten efectos idempotentes. El cierre de una llamada incierta nunca vuelve a ejecutar el consumidor.
/// </summary>
internal sealed class DispatchReceiver(
    NpgsqlDataSource database, DispatchMessageReader reader, QueuedMessageRunner runner,
    TimeProvider clock, IOptions<QueueOptions> options)
{
    internal const double RetryJitter = 0.25;
    private static readonly TimeSpan ClosureTimeout = TimeSpan.FromSeconds(30);
    private static readonly ActivitySource Trace = new("ArquitecturaBaseMultitenant.Dispatch");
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
        if (await close.ExecuteNonQueryAsync(ct) != 1) return Reject;
        if (outcome.Status == "review" && claim.Message is IOrganizationTurnMessage turn)
            await runner.ReleaseTurnAsync(turn, claim.Definition, ct);
        return outcome.Decision;
    }

    private async Task<Outcome> ExecuteAsync(Claim claim, CancellationToken ct)
    {
        var definition = claim.Definition;
        if (!claim.CloseOnly && !await runner.CanDispatchAsync(definition, ct))
        {
            return new("ready", false, new(DispatchAction.Defer, clock.GetUtcNow().AddSeconds(options.Value.KeyRingRetrySeconds)));
        }

        using var activity = Trace.StartActivity(definition.Identity, ActivityKind.Consumer,
            ActivityContext.TryParse(claim.TraceParent, null, isRemote: true, out var parent) ? parent : default);
        using var timeout = new CancellationTokenSource(definition.EffectiveExecutionTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, timeout.Token);
        // El tipo se obtiene exclusivamente del catálogo local, nunca de la cabecera AMQP.
        var adapter = (IInvocation)Activator.CreateInstance(typeof(Invocation<>).MakeGenericType(definition.MessageType))!;
        if (claim.CloseOnly) return await CloseAsync(adapter, claim, ct);
        try
        {
            var failure = await adapter.RunAsync(runner, claim, linked.Token);
            if (failure is null) return new("done", true, Ack);
            if (failure.GiveUpFailed) return new("review", true, Reject);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            runner.ReportTimeCut(definition, claim.Attempt, claim.Message.TenantId, definition.EffectiveExecutionTimeout);
            // El cierre tiene su propio plazo. Si se apaga la copia, la reserva queda para el relevo.
            if (!CanRepeat(claim.Message, definition)) return new("review", true, Reject);
        }

        if (claim.Attempt > definition.RetryDelays.Count)
        {
            if (definition.OnInterruption == QueuedMessageInterruption.RetryThenClose)
                return await CloseAsync(adapter, claim, ct);
            if (claim.Message is not IOrganizationTurnMessage && !definition.IsDrainSignal)
                return new("failed", true, Reject);
            if (claim.Attempt > definition.RetryDelays.Count + 1)
                return new(definition.IsDrainSignal ? "failed" : "review", true, Reject);
            // Una sola oportunidad adicional con el mismo evento. Dejar pasar el bloqueo transitorio.
            var recovery = definition.RetryDelays.LastOrDefault(ClosureTimeout);
            return new("ready", true, new(DispatchAction.Defer, clock.GetUtcNow() + RetryWait(recovery)));
        }
        var delay = definition.RetryDelays[claim.Attempt - 1];
        return new("ready", true, new(DispatchAction.Defer, clock.GetUtcNow() + RetryWait(delay)));
    }

    private async Task<Outcome> CloseAsync(IInvocation adapter, Claim claim, CancellationToken ct)
    {
        using var deadline = new CancellationTokenSource(ClosureTimeout, clock);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        try
        {
            var result = await adapter.CloseAsync(runner, claim, linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            runner.ReportTimeCut(claim.Definition, claim.Attempt, claim.Message.TenantId, ClosureTimeout);
            return new("review", true, Reject);
        }
    }

    internal static TimeSpan RetryWait(TimeSpan delay) =>
        delay + TimeSpan.FromMilliseconds(Math.Floor(delay.TotalMilliseconds * RetryJitter * Random.Shared.NextDouble()));

    // La lectura no reclama nada. La escritura vuelve a validar el origen y la revisión y solo
    // reserva si siguen vigentes las dos versiones leídas, incluso al competir por la primera entrega.
    // Guardar la confirmación del broker cambia el xmin del evento. Comparar solo los datos
    // que autorizan la ejecución. El efecto conserva su propio xmin para excluir otras reservas.
    private const string Source = """
        sha256(record_send(ROW(e.effect_key,e.revision,e.contract_version,e.tenant_id,e.payload,e.delivery_at))) AS event_version,
        EXISTS (SELECT 1 FROM dispatch.dispatch_events newer WHERE newer.origin=e.origin
                AND newer.effect_key=e.effect_key AND newer.revision>e.revision) AS superseded
        FROM dispatch.dispatch_events e JOIN dispatch.dispatch_owner o USING (origin)
        WHERE e.origin=$1 AND o.lineage_id=$2 AND e.event_id=$3 AND e.queue=$4 AND e.contract=$5
          AND CASE WHEN e.file_count IS NOT NULL THEN
            e.contract='files.delete-stored-files' AND e.file_count BETWEEN 1 AND 100 AND e.route_generation IS NOT NULL
            AND (SELECT count(*)=e.file_count AND bool_and(m.origin=e.origin AND m.revision=e.revision)
                        AND e.payload=convert_to(jsonb_build_object('TenantId',e.tenant_id,
                            'FileIds',array_agg(m.file_id ORDER BY m.file_id))::text,'UTF8')
                 FROM dispatch.file_members m WHERE m.event_id=e.event_id)
          ELSE true END
          AND NOT e.quarantined AND NOT EXISTS (
            SELECT 1 FROM dispatch.dispatch_effects prior
            WHERE prior.origin=e.origin AND prior.effect_key=e.effect_key
              AND prior.tenant_id IS DISTINCT FROM e.tenant_id)
          AND NOT EXISTS (
            SELECT 1 FROM dispatch.dispatch_events other
            WHERE other.origin=e.origin AND other.effect_key=e.effect_key
              AND other.tenant_id IS DISTINCT FROM e.tenant_id)
        """;

    private async Task<(DispatchDecision Decision, Claim? Claim)> ClaimAsync(Delivery delivery, CancellationToken ct)
    {
        var snapshot = await ReadAsync(delivery, ct);
        if (snapshot is null) return (Reject, null);
        if (snapshot.Status is "done" or "failed" or "review") return (Ack, null);
        var now = clock.GetUtcNow();
        if (snapshot.Until is { } until && until > now) return (new(DispatchAction.Defer, until), null);
        var expired = snapshot.Status == "sending";
        if (!expired && !snapshot.Superseded)
        {
            if (snapshot.Planned is { } planned && planned > now) return (new(DispatchAction.Defer, planned), null);
            if (snapshot.NotBefore is { } due && due > now) return (new(DispatchAction.Defer, due), null);
        }

        var reservation = Decide(snapshot, now);
        // Si esta copia no puede cerrar, conservar la reserva vencida para el relevo.
        if (reservation.Claim is { CloseOnly: true } closing && !await runner.CanDispatchAsync(closing.Definition, ct))
            return (new(DispatchAction.Defer, now.AddSeconds(options.Value.KeyRingRetrySeconds)), null);
        if (!await ReserveAsync(delivery, snapshot, reservation, now, ct))
        {
            // Otra entrega o una revisión cambió la fila. Reentregar antes del ACK, sin ejecutar el efecto.
            return (new(DispatchAction.Defer, now), null);
        }
        if (reservation.Status == "done") return (Ack, null);
        if (reservation.Status == "review" && snapshot.Body is
            { Message: IOrganizationTurnMessage turn, Definition: { } turnDefinition })
            await runner.ReleaseTurnAsync(turn, turnDefinition, ct);
        return (reservation.Wake is { } wake ? new(DispatchAction.Defer, wake) : Reject, reservation.Claim);
    }

    private async Task<Snapshot?> ReadAsync(Delivery delivery, CancellationToken ct)
    {
        await using var open = database.CreateCommand($"""
            WITH source AS (SELECT e.*, {Source})
            SELECT e.event_version,f.xmin,e.contract_version,e.tenant_id,e.payload,e.delivery_at,
                   coalesce(f.status,'ready'),coalesce(f.attempts,0),f.lease_expires_at,
                   f.not_before,f.first_unknown_at,e.superseded
            FROM source e LEFT JOIN dispatch.dispatch_effects f USING (origin,effect_key,revision)
            """);
        delivery.Bind(open);
        await using var row = await open.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) return null;
        var body = reader.Read(delivery.Contract, row.GetInt32(2), delivery.Queue,
            row.IsDBNull(3) ? null : row.GetGuid(3), row.GetFieldValue<byte[]>(4));
        return new(row.GetFieldValue<byte[]>(0), row.IsDBNull(1) ? null : row.GetFieldValue<uint>(1),
            body, At(row, 5), row.GetString(6), row.GetInt32(7), At(row, 8), At(row, 9), At(row, 10), row.GetBoolean(11));
    }

    private static bool CanRepeat(IQueuedMessage? message, QueuedMessageDefinition? definition) =>
        message is DeleteStoredFiles or IOrganizationTurnMessage || definition?.IsDrainSignal == true
            || definition?.OnInterruption is QueuedMessageInterruption.Retry or QueuedMessageInterruption.RetryThenClose;

    private Reservation Decide(Snapshot snapshot, DateTimeOffset now)
    {
        var abandoned = snapshot.Status == "sending";
        if (abandoned && !CanRepeat(snapshot.Body.Message, snapshot.Body.Definition))
            return new("review", snapshot.FirstUnknown);
        if (snapshot.Superseded) return new("done", snapshot.FirstUnknown);
        if (snapshot.Body is { Status: DispatchReadStatus.Ready, Definition: { } definition, Message: { } message })
        {
            // La copia anterior no llegó al cierre. Contar ese intento al cambiar el token bajo el mismo xmin.
            var interrupted = abandoned ? 1 : 0;
            var attempts = checked(snapshot.Attempts + interrupted);
            // Si la última copia cayó durante el cierre, solo se repite el cierre idempotente.
            var requiresClosure = definition.OnInterruption == QueuedMessageInterruption.RetryThenClose;
            if (requiresClosure && attempts > definition.RetryDelays.Count)
            {
                var closing = new Claim(Guid.NewGuid(), message, definition, attempts, snapshot.Body.TraceParent, CloseOnly: true);
                return new("sending", snapshot.FirstUnknown, closing, now + ClosureTimeout);
            }
            // Turnos y señales de drenaje recuperan una vez. Los efectos se reclaman por ítem.
            // Una segunda interrupción queda visible en revisión sin crear otra cadena de turnos.
            if (message is IOrganizationTurnMessage || definition.IsDrainSignal)
            {
                if (attempts > definition.RetryDelays.Count + 1)
                    return new(definition.IsDrainSignal ? "failed" : "review", snapshot.FirstUnknown, Interrupted: interrupted);
            }
            else if (abandoned && attempts > definition.RetryDelays.Count)
                return new("failed", snapshot.FirstUnknown, Interrupted: interrupted);
            var claim = new Claim(Guid.NewGuid(), message, definition, checked(attempts + 1), snapshot.Body.TraceParent);
            var until = now + definition.EffectiveExecutionTimeout;
            if (requiresClosure && attempts == definition.RetryDelays.Count) until += ClosureTimeout;
            return new("sending", snapshot.FirstUnknown, claim, until, Interrupted: interrupted);
        }
        if (snapshot.Body.Status != DispatchReadStatus.Unknown) return new("review", snapshot.FirstUnknown);

        var first = snapshot.FirstUnknown ?? now;
        var deadline = first.AddSeconds(options.Value.UnknownMessageMaxAgeSeconds);
        if (now >= deadline) return new("failed", first);
        var retry = now.AddSeconds(options.Value.UnknownMessageRetrySeconds);
        return new("ready", first, Wake: retry < deadline ? retry : deadline);
    }

    private async Task<bool> ReserveAsync(
        Delivery delivery, Snapshot snapshot, Reservation next, DateTimeOffset now, CancellationToken ct)
    {
        await using var update = database.CreateCommand($"""
            WITH source AS MATERIALIZED (
                SELECT e.*, {Source}
                ORDER BY o.origin,e.event_id FOR SHARE OF o,e
            )
            INSERT INTO dispatch.dispatch_effects AS f
                (origin,effect_key,revision,tenant_id,status,attempt_token,lease_expires_at,not_before,first_unknown_at,resolved_at)
            SELECT e.origin,e.effect_key,e.revision,e.tenant_id,$6,$7,$8,$9,$10,CASE WHEN $6 IN ('done','failed') THEN $11 END
            FROM source e
            WHERE e.event_version=$12 AND e.superseded=$13
              AND ($14 IS NULL OR EXISTS (
                  SELECT 1 FROM dispatch.dispatch_effects prior WHERE prior.origin=e.origin
                    AND prior.effect_key=e.effect_key AND prior.revision=e.revision AND prior.xmin=$14))
            ON CONFLICT (origin,effect_key,revision) DO UPDATE
            SET status=excluded.status, attempts=f.attempts+$15, attempt_token=excluded.attempt_token, lease_expires_at=excluded.lease_expires_at,
                not_before=excluded.not_before, first_unknown_at=excluded.first_unknown_at, resolved_at=excluded.resolved_at
            WHERE f.xmin=$14 AND f.tenant_id IS NOT DISTINCT FROM excluded.tenant_id
            """);
        delivery.Bind(update);
        update.Parameters.AddWithValue(next.Status);
        update.Parameters.AddWithValue(NpgsqlDbType.Uuid, (object?)next.Claim?.Token ?? DBNull.Value);
        update.Parameters.AddWithValue(NpgsqlDbType.TimestampTz, (object?)next.Expires ?? DBNull.Value);
        update.Parameters.AddWithValue(NpgsqlDbType.TimestampTz, (object?)next.Wake ?? DBNull.Value);
        update.Parameters.AddWithValue(NpgsqlDbType.TimestampTz, (object?)next.FirstUnknown ?? DBNull.Value);
        update.Parameters.AddWithValue(now);
        update.Parameters.AddWithValue(snapshot.EventVersion);
        update.Parameters.AddWithValue(snapshot.Superseded);
        update.Parameters.AddWithValue(NpgsqlDbType.Xid, (object?)snapshot.EffectVersion ?? DBNull.Value);
        update.Parameters.AddWithValue(next.Interrupted);
        return await update.ExecuteNonQueryAsync(ct) == 1;
    }

    private sealed record Snapshot(byte[] EventVersion, uint? EffectVersion, DispatchReadResult Body, DateTimeOffset? Planned,
        string Status, int Attempts, DateTimeOffset? Until, DateTimeOffset? NotBefore, DateTimeOffset? FirstUnknown, bool Superseded);

    private sealed record Reservation(string Status, DateTimeOffset? FirstUnknown, Claim? Claim = null,
        DateTimeOffset? Expires = null, DateTimeOffset? Wake = null, int Interrupted = 0);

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
    private sealed record Claim(Guid Token, IQueuedMessage Message, QueuedMessageDefinition Definition, int Attempt, string? TraceParent,
        bool CloseOnly = false);

    private interface IInvocation
    {
        Task<QueuedMessageRunner.AttemptFailure?> RunAsync(QueuedMessageRunner runner, Claim claim, CancellationToken ct);
        Task<Outcome> CloseAsync(QueuedMessageRunner runner, Claim claim, CancellationToken ct);
    }

    private sealed class Invocation<TMessage> : IInvocation where TMessage : class, IQueuedMessage
    {
        public Task<QueuedMessageRunner.AttemptFailure?> RunAsync(QueuedMessageRunner runner, Claim claim, CancellationToken ct) =>
            runner.RunAttemptAsync((TMessage)claim.Message, claim.Definition, claim.Attempt, ct);

        public async Task<Outcome> CloseAsync(QueuedMessageRunner runner, Claim claim, CancellationToken ct) =>
            new(await runner.RunGiveUpAsync((TMessage)claim.Message, claim.Definition, ct) ? "failed" : "review", true, Reject);
    }
}
