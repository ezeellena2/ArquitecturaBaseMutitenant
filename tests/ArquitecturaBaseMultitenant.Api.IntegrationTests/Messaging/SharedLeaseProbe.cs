using System.Collections.Concurrent;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

// Solo en el servidor descartable del ensayo. Cada copia crea su propia sonda, sin memoria compartida.
internal sealed class SharedLeaseProbe
{
    internal ConcurrentQueue<Guid> Claims { get; } = new();
    internal ConcurrentQueue<Guid> Deferred { get; } = new();
    internal Func<CancellationToken, Task>? BeforeCommit { get; set; }

    internal void Register(IServiceCollection services) =>
        services.AddScoped(sp => new Lazy<IMessageQueue?>(() => new LeaseQueue(
            sp.GetRequiredService<IMessageQueue>(), sp.GetRequiredService<ApplicationDbContext>(),
            sp.GetRequiredService<IAfterCommit>(), this)));

    internal static async Task InstallAsync(NpgsqlDataSource admin, CancellationToken ct)
    {
        await using var install = admin.CreateCommand("""
            CREATE INDEX probe_due ON dispatch.dispatch_events(origin,route_generation,delivery_at)
              WHERE queue='outbox' AND delivery_at IS NOT NULL AND NOT quarantined;
            CREATE FUNCTION messaging.probe_lease(due timestamptz, body bytea)
            RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$
            DECLARE r dispatch.routes%ROWTYPE; alarm dispatch.dispatch_events%ROWTYPE;
            BEGIN
                SELECT * INTO STRICT r FROM dispatch.routes WHERE family='outbox' FOR SHARE;
                IF NOT r.rabbit THEN RETURN false; END IF;
                -- El receptor toma FOR SHARE antes de reservar el efecto. Si alguien ya tiene el
                -- bloqueo, preferimos otra señal a depender de una que ya se está consumiendo.
                SELECT * INTO alarm FROM dispatch.dispatch_events
                WHERE origin=r.origin AND route_generation=r.generation AND queue='outbox'
                  AND contract='messaging.drain-outbox' AND contract_version=1 AND tenant_id IS NULL
                  AND payload=body AND NOT quarantined AND delivery_at>=due
                  AND delivery_at<=due+interval '5 seconds' AND delivery_at>clock_timestamp()
                ORDER BY delivery_at LIMIT 1 FOR NO KEY UPDATE SKIP LOCKED;
                IF FOUND AND NOT EXISTS (SELECT FROM dispatch.dispatch_effects f WHERE f.origin=r.origin
                    AND f.effect_key=alarm.effect_key AND f.revision=alarm.revision) THEN
                    RETURN true;
                END IF;
                RETURN messaging.route_message('outbox','messaging.drain-outbox',NULL,body,
                    greatest(interval '0',due+interval '5 seconds'-clock_timestamp()));
            END $$;
            REVOKE ALL ON FUNCTION messaging.probe_lease(timestamptz,bytea) FROM PUBLIC;
            GRANT EXECUTE ON FUNCTION messaging.probe_lease(timestamptz,bytea) TO mt_app;
            """);
        await install.ExecuteNonQueryAsync(ct);
    }

    private sealed class LeaseQueue(IMessageQueue inner, ApplicationDbContext db, IAfterCommit committed,
        SharedLeaseProbe probe) : IMessageQueue
    {
        public Task SendAsync<T>(T message, CancellationToken ct) where T : class, IQueuedMessage =>
            inner.SendAsync(message, ct);

        public async Task SendAsync<T>(T message, TimeSpan delay, CancellationToken ct) where T : class, IQueuedMessage
        {
            // El reclamo puede haber conciliado otras filas antes de tomar una reserva.
            // Ante varias fechas posibles conservamos los avisos originales.
            var changed = db.ChangeTracker.Entries<OutboxMessage>()
                .Where(e => e.State == EntityState.Modified && e.Property(m => m.LeaseId).IsModified)
                .Select(e => e.Entity).Where(m => m.LeaseExpiresAtUtc != null || m.NextAttemptAtUtc != null)
                .Take(2).ToArray();
            if (message is DrainOutbox alarm && changed is [var row] && row.LeaseExpiresAtUtc is { } due)
            {
                var body = JsonSerializer.SerializeToUtf8Bytes(alarm);
                var routed = await db.Database.SqlQuery<bool>($"""
                    SELECT messaging.probe_lease({due}, {body}) AS "Value"
                    """).SingleAsync(ct);
                if (routed)
                {
                    if (row.Channel == "whatsapp") committed.Add(() => probe.Claims.Enqueue(row.Id));
                    if (probe.BeforeCommit is { } pause) await pause(ct);
                    return;
                }
            }
            if (message is DrainOutbox && changed is [{ Channel: "whatsapp", Status: OutboxStatus.Pending, LeaseId: null } deferred])
                committed.Add(() => probe.Deferred.Enqueue(deferred.Id));
            await inner.SendAsync(message, delay, ct);
        }
    }
}
