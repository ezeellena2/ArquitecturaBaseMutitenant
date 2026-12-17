using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    private static async Task RecoverExhaustedDrainAsync(NpgsqlDataSource admin, OutboxDispatchClaim stuck, CancellationToken ct)
    {
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "despliegue", "conciliar-salida.sql"), ct);
        await using var session = await admin.OpenConnectionAsync(ct);
        foreach (var change in new[]
        {
            "all_channels=false", "db='otra'", "lineage_id=gen_random_uuid()", "route_version=route_version+1",
            "event_version='0'", "effect_version='0'", "tenant_id=gen_random_uuid()", "lease_id=gen_random_uuid()"
        })
        {
            var invalid = await Assert.ThrowsAsync<PostgresException>(() => RunAsync("UPDATE outbox_recovery SET " + change));
            Assert.Equal(PostgresErrorCodes.RaiseException, invalid.SqlState);
        }

        // La misma autorización no puede insertar dos señales, aun antes del commit del operador.
        var duplicate = await Assert.ThrowsAsync<PostgresException>(() => RunAsync("", twice: true));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        await RunAsync("");

        async Task RunAsync(string change, bool twice = false)
        {
            await using var tx = await session.BeginTransactionAsync(ct);
            await using var manifest = new NpgsqlCommand("""
                CREATE TEMP TABLE outbox_recovery ON COMMIT DROP AS
                SELECT current_database() AS db, o.origin, o.lineage_id, o.generation, r.generation AS route_version,
                       e.event_id, e.xmin::text AS event_version, f.xmin::text AS effect_version, true AS all_channels,
                       m."Id" AS message_id, m."TenantId" AS tenant_id, m."LeaseId" AS lease_id, m."Channel" AS channel
                FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
                JOIN dispatch.dispatch_owner o USING(origin)
                JOIN dispatch.routes r ON r.family=e.queue AND r.origin=o.origin
                JOIN platform."OutboxMessages" m ON m."Id"=$1
                WHERE e.queue='outbox' AND f.status='failed'
                """, session, tx);
            manifest.Parameters.AddWithValue(stuck.MessageId);
            await manifest.ExecuteNonQueryAsync(ct);
            await using var recover = new NpgsqlCommand(change + ";" + script, session, tx);
            await recover.ExecuteNonQueryAsync(ct);
            if (twice) await recover.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
        }
    }
}
