using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class DispatchCutoverTests
{
    private static async Task LoseAndRestoreAsync(NpgsqlDataSource admin, string[] queues, int expected,
        string publisher, string password, DispatchMetrics metrics, CancellationToken ct)
    {
        await using var session = await admin.OpenConnectionAsync(ct);
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "despliegue", "recuperar-colas.sql"), ct);
        await using (var lost = BuildBroker(password))
        {
            var old = await StartBrokerAsync(lost, password, ct);
            await using var connection = await old.CreateConnectionAsync(ct);
            await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
            await DeclareQueuesAsync(channel, queues, ct);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            stop.CancelAfter(TimeSpan.FromSeconds(60));
            var sending = new DispatchPublisher(publisher, "local", old, TimeProvider.System, metrics).RunAsync(stop.Token);
            try
            {
                await WaitForAsync(admin, $"SELECT count(*)={expected} FROM dispatch.dispatch_events WHERE published_at IS NOT NULL",
                    sending, stop.Token);
                await RejectAsync("");
            }
            finally
            {
                await stop.CancelAsync();
                await sending;
            }
        }

        await RejectAsync("UPDATE queue_recovery SET generation=generation-1");
        if (queues is ["outbox"])
        {
            // El ensayo de reservas solo tiene una señal compartida, sin filas de las otras familias.
            await RestoreAsync("", "");
            await RejectAsync("");
            return;
        }
        await RejectAsync("UPDATE queue_recovery SET tenant_id=gen_random_uuid() WHERE queue='forms'");
        await RejectAsync("UPDATE queue_recovery SET tenant_id=gen_random_uuid() WHERE contract='whatsapp.sync-templates'");
        await RejectAsync("", "UPDATE dispatch.dispatch_events SET queue='work' WHERE contract='whatsapp.sync-templates';");
        await RejectAsync("", """
            UPDATE dispatch.dispatch_effects f SET status='done', resolved_at=now(), attempt_token=NULL, lease_expires_at=NULL
            FROM dispatch.dispatch_events e WHERE e.contract='whatsapp.sync-templates'
              AND (e.origin,e.effect_key,e.revision)=(f.origin,f.effect_key,f.revision);
            """);
        await RejectAsync("", """
            UPDATE dispatch.dispatch_effects f SET lease_expires_at=now()+interval '1 hour'
            FROM dispatch.dispatch_events e WHERE e.contract='whatsapp.sync-templates'
              AND (e.origin,e.effect_key,e.revision)=(f.origin,f.effect_key,f.revision);
            """);
        await RejectAsync("INSERT INTO queue_recovery SELECT * FROM queue_recovery LIMIT 1");
        await RejectAsync("UPDATE dispatch.routes SET rabbit=true WHERE family='assistant'");
        await RejectAsync("UPDATE dispatch.dispatch_events SET delivery_at=now() WHERE queue='assistant'");
        await RejectAsync("UPDATE dispatch.dispatch_effects SET lease_expires_at=now()+interval '1 hour'");
        await RejectAsync("UPDATE queue_recovery SET route_version=route_version-1 WHERE queue='work'");
        await RejectAsync("UPDATE queue_recovery SET db='other'");
        foreach (var status in new[] { "done", "review", "failed", "sending" })
        {
            var insert = $"""
                INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,resolved_at,attempt_token,lease_expires_at)
                SELECT origin,effect_key,revision,tenant_id,'{status}',
                    CASE WHEN '{status}' IN ('done','failed') THEN now() END,
                    CASE WHEN '{status}'='sending' THEN gen_random_uuid() END,
                    CASE WHEN '{status}'='sending' THEN now()-interval '1 hour' END
                FROM dispatch.dispatch_events WHERE contract='assistant.execute-turn' LIMIT 1;
                """;
            await RejectAsync("", insert);
        }
        await using var count = admin.CreateCommand("SELECT count(*) FROM dispatch.dispatch_events WHERE published_at IS NULL");
        Assert.Equal(0L, await count.ExecuteScalarAsync(ct));
        await RestoreAsync("", """
            INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,not_before)
            SELECT origin,effect_key,revision,tenant_id,'ready',now()+interval '2 seconds'
            FROM dispatch.dispatch_events WHERE contract='assistant.execute-turn' LIMIT 1;
            """);
        Assert.Equal((long)expected, await count.ExecuteScalarAsync(ct));
        await RejectAsync("");

        async Task RejectAsync(string tamper, string before = "")
        {
            var error = await Assert.ThrowsAsync<PostgresException>(() => RestoreAsync(tamper, before));
            Assert.Equal(PostgresErrorCodes.RaiseException, error.SqlState);
        }

        async Task RestoreAsync(string tamper, string before)
        {
            await using var tx = await session.BeginTransactionAsync(ct);
            await using var inventory = new NpgsqlCommand(before + """
                CREATE TEMP TABLE queue_recovery ON COMMIT DROP AS
                SELECT current_database() AS db,o.origin,o.lineage_id,o.generation,r.generation AS route_version,
                    e.queue,e.contract,e.tenant_id,e.event_id,e.xmin::text AS event_version,f.xmin::text AS effect_version
                FROM dispatch.dispatch_events e JOIN dispatch.dispatch_owner o USING(origin)
                JOIN dispatch.routes r ON r.origin=e.origin AND r.family=e.queue
                LEFT JOIN dispatch.dispatch_effects f ON f.origin=e.origin AND f.effect_key=e.effect_key AND f.revision=e.revision;
                """ + tamper, session, tx);
            await inventory.ExecuteNonQueryAsync(ct);
            await using var restore = new NpgsqlCommand(script, session, tx);
            await restore.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
        }
    }

    private static async Task AssertRecoveredTemplateAsync(NpgsqlDataSource admin, QueuedMessageCatalog catalog,
        Guid tenantId, Guid? operationId, CancellationToken ct)
    {
        await using var read = admin.CreateCommand("""
            SELECT payload FROM dispatch.dispatch_events
            WHERE contract='whatsapp.sync-templates' AND published_at IS NULL
            """);
        var payload = Assert.IsType<byte[]>(await read.ExecuteScalarAsync(ct));
        using var json = JsonDocument.Parse(payload);
        Assert.Equal(operationId.HasValue, json.RootElement.TryGetProperty("OperationId", out _));
        var reader = new DispatchMessageReader(catalog);
        var result = reader.Read("whatsapp.sync-templates", 1, "whatsapp", tenantId, payload);
        Assert.Equal(operationId, Assert.IsType<SyncWhatsAppTemplates>(result.Message).OperationId);
        Assert.Equal(DispatchReadStatus.Invalid, reader.Read("whatsapp.sync-templates", 1, "whatsapp", Guid.NewGuid(), payload).Status);
    }
}
