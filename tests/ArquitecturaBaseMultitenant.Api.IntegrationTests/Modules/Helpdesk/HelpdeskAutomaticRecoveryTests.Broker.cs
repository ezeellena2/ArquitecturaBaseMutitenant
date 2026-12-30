using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Npgsql;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

public sealed partial class HelpdeskAutomaticRecoveryTests
{
    private static async Task<Guid> PublishedHelpdeskEventAsync(ApiFactory database, Guid tenant, CancellationToken ct, bool deferred = false)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stop.CancelAfter(TimeSpan.FromSeconds(40));
        await using var db = new NpgsqlConnection(database.AdminConnectionString);
        await db.OpenAsync(stop.Token);
        await using var query = new NpgsqlCommand("""
            SELECT event_id FROM dispatch.dispatch_events WHERE queue='helpdesk' AND contract='helpdesk.sync-requests'
              AND origin='local' AND tenant_id=$1 AND published_at IS NOT NULL AND (delivery_at IS NOT NULL)=$2
            """, db);
        query.Parameters.AddWithValue(tenant);
        query.Parameters.AddWithValue(deferred);
        while (true)
        {
            if (await query.ExecuteScalarAsync(stop.Token) is Guid id) return id;
            await Task.Delay(100, stop.Token);
        }
    }

    // El consumidor estuvo apagado y ya se detuvo el productor. Solo se pierde el puntero identificado,
    // sin detener el broker compartido ni purgar la cola. La base conserva el efecto original.
    private static async Task LoseHelpdeskPointerAsync(ApiFactory database, Guid tenant, Guid eventId, CancellationToken ct)
    {
        var uri = database.DispatchSettings.Single(x => x.Key == "ConnectionStrings:file-broker").Value!;
        var broker = new ConnectionFactory { Uri = new Uri(uri), AutomaticRecoveryEnabled = false };
        Assert.StartsWith("test_", broker.VirtualHost);
        await using (var connection = await broker.CreateConnectionAsync(ct))
        await using (var channel = await connection.CreateChannelAsync(cancellationToken: ct))
        {
            var pointer = await channel.BasicGetAsync("dispatch.helpdesk", false, ct);
            Assert.NotNull(pointer);
            Assert.Equal(eventId.ToByteArray(), pointer.Body.ToArray());
            Assert.Equal("helpdesk.sync-requests", pointer.BasicProperties.Type);
            await channel.BasicAckAsync(pointer.DeliveryTag, false, ct);
            Assert.Null(await channel.BasicGetAsync("dispatch.helpdesk", false, ct));
        }

        await using var admin = NpgsqlDataSource.Create(database.AdminConnectionString);
        var scripts = Path.Combine(AppContext.BaseDirectory, "despliegue");
        var change = await File.ReadAllTextAsync(Path.Combine(scripts, "cambiar-ruta-cola.sql"), ct);
        var recovery = await File.ReadAllTextAsync(Path.Combine(scripts, "recuperar-colas.sql"), ct);
        await SetRecoveryRouteAsync(admin, change, eventId, tenant, "pause", ct);
        await using var session = await admin.OpenConnectionAsync(ct);
        await using var tx = await session.BeginTransactionAsync(ct);
        await using var inventory = new NpgsqlCommand("""
            CREATE TEMP TABLE queue_recovery ON COMMIT DROP AS
            SELECT current_database() AS db,o.origin,o.lineage_id,o.generation,r.generation AS route_version,
                e.queue,e.contract,e.tenant_id,e.event_id,e.xmin::text AS event_version,f.xmin::text AS effect_version
            FROM dispatch.dispatch_events e JOIN dispatch.dispatch_owner o USING(origin)
            JOIN dispatch.routes r ON r.origin=e.origin AND r.family=e.queue
            LEFT JOIN dispatch.dispatch_effects f ON f.origin=e.origin AND f.effect_key=e.effect_key AND f.revision=e.revision
            WHERE e.queue='helpdesk' AND e.tenant_id=$1 AND e.event_id=$2 AND e.published_at IS NOT NULL
            """, session, tx);
        inventory.Parameters.AddWithValue(tenant);
        inventory.Parameters.AddWithValue(eventId);
        await inventory.ExecuteNonQueryAsync(ct);
        await using var restore = new NpgsqlCommand(recovery, session, tx);
        await restore.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        await SetRecoveryRouteAsync(admin, change, eventId, tenant, "rabbitmq", ct);
    }

    private static async Task SetRecoveryRouteAsync(NpgsqlDataSource admin, string script, Guid eventId,
        Guid tenant, string target, CancellationToken ct)
    {
        await using var session = await admin.OpenConnectionAsync(ct);
        await using var tx = await session.BeginTransactionAsync(ct);
        await using var request = new NpgsqlCommand("""
            CREATE TEMP TABLE queue_cutover ON COMMIT DROP AS
            SELECT current_database() AS db,o.origin,o.lineage_id,r.family,r.generation,$1::text AS target
            FROM dispatch.dispatch_events e JOIN dispatch.dispatch_owner o USING(origin)
            JOIN dispatch.routes r ON r.origin=e.origin AND r.family=e.queue
            WHERE e.origin='local' AND e.queue='helpdesk' AND e.contract='helpdesk.sync-requests'
              AND e.event_id=$2 AND e.tenant_id=$3
            """, session, tx);
        request.Parameters.AddWithValue(target);
        request.Parameters.AddWithValue(eventId);
        request.Parameters.AddWithValue(tenant);
        await request.ExecuteNonQueryAsync(ct);
        await using var apply = new NpgsqlCommand(script, session, tx);
        await apply.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
    }
}
