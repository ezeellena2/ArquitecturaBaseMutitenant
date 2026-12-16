using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Prepara solo los recursos locales de Aspire. Nunca modifica la ruta.</summary>
internal static class FileDispatchDevelopment
{
    internal static async Task PrepareAsync(FileDispatchSettings settings, IConfiguration configuration,
        IEnumerable<string> queues, CancellationToken ct)
    {
        var publisher = new NpgsqlConnectionStringBuilder(settings.Publisher);
        var receiver = new NpgsqlConnectionStringBuilder(settings.Receiver);
        var bootstrap = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("postgres-bootstrap"));
        if (settings.Origin != "local" || bootstrap.Host is not ("localhost" or "127.0.0.1") ||
            bootstrap.Host != publisher.Host || bootstrap.Port != publisher.Port ||
            settings.Broker.HostName is not ("localhost" or "127.0.0.1") ||
            string.IsNullOrWhiteSpace(publisher.Password) || string.IsNullOrWhiteSpace(receiver.Password))
            throw new InvalidOperationException("File dispatch bootstrap requires local Aspire resources.");

        bootstrap.Database = publisher.Database;
        bootstrap.Pooling = false;
        await using (var db = new NpgsqlConnection(bootstrap.ConnectionString))
        {
            await db.OpenAsync(ct);
            await using var tx = await db.BeginTransactionAsync(ct);
            await using var gate = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended('dispatch:setup',0))", db);
            await gate.ExecuteNonQueryAsync(ct);
            await DatabaseBootstrapExtensions.EnsureRoleAsync(db, "file_publisher", publisher.Password, ct);
            await DatabaseBootstrapExtensions.EnsureRoleAsync(db, "file_receiver", receiver.Password, ct);
            await using var prepare = new NpgsqlCommand(Grants, db);
            await prepare.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
        }

        await using var connection = await settings.Broker.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        foreach (var queue in queues)
        {
            await channel.QueueDeclareAsync("failed." + queue, true, false, false,
                new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
            await channel.QueueDeclareAsync("dispatch." + queue, true, false, false, new Dictionary<string, object?>
            {
                ["x-queue-type"] = "quorum",
                ["x-overflow"] = "reject-publish",
                ["x-dead-letter-exchange"] = "",
                ["x-dead-letter-routing-key"] = "failed." + queue,
                ["x-dead-letter-strategy"] = "at-least-once"
            }, cancellationToken: ct);
        }
    }

    private const string Grants = """
        GRANT USAGE ON SCHEMA dispatch TO file_publisher, file_receiver;
        GRANT SELECT ON dispatch.dispatch_owner TO file_publisher, file_receiver;
        GRANT SELECT(family,origin) ON dispatch.routes TO file_publisher, file_receiver;
        GRANT SELECT ON dispatch.dispatch_events, dispatch.file_members TO file_receiver;
        GRANT SELECT(origin,event_id,contract,queue,delivery_at,inserted_at,fairness_key,attempts,published_at,quarantined,retry_at)
            ON dispatch.dispatch_events TO file_publisher;
        GRANT UPDATE(generation) ON dispatch.dispatch_owner TO file_publisher, file_receiver;
        GRANT UPDATE(published_at,published_by,attempts,last_error,quarantined,retry_at)
            ON dispatch.dispatch_events TO file_publisher;
        GRANT SELECT, INSERT, UPDATE ON dispatch.dispatch_effects TO file_receiver;
        GRANT UPDATE(attempts) ON dispatch.dispatch_events TO file_receiver;
        ALTER TABLE dispatch.dispatch_owner ENABLE ROW LEVEL SECURITY;
        ALTER TABLE dispatch.dispatch_events ENABLE ROW LEVEL SECURITY;
        DROP POLICY IF EXISTS files_read ON dispatch.dispatch_owner;
        DROP POLICY IF EXISTS files_read ON dispatch.dispatch_events;
        DROP POLICY IF EXISTS files_publish ON dispatch.dispatch_owner;
        DROP POLICY IF EXISTS files_publish ON dispatch.dispatch_events;
        DROP POLICY IF EXISTS files_lock ON dispatch.dispatch_owner;
        DROP POLICY IF EXISTS files_lock ON dispatch.dispatch_events;
        CREATE POLICY files_read ON dispatch.dispatch_owner FOR SELECT TO file_receiver,file_publisher USING (origin='local');
        CREATE POLICY files_read ON dispatch.dispatch_events FOR SELECT TO file_receiver,file_publisher USING (origin='local' AND (queue='files' OR queue IN (SELECT family FROM dispatch.routes WHERE origin='local')));
        CREATE POLICY files_publish ON dispatch.dispatch_owner FOR UPDATE TO file_publisher USING (origin='local');
        CREATE POLICY files_publish ON dispatch.dispatch_events FOR UPDATE TO file_publisher USING (origin='local' AND (queue='files' OR queue IN (SELECT family FROM dispatch.routes WHERE origin='local')));
        -- Permitir FOR SHARE al receptor sin autorizar la modificación de ninguna fila.
        CREATE POLICY files_lock ON dispatch.dispatch_owner FOR UPDATE TO file_receiver USING (origin='local') WITH CHECK (false);
        CREATE POLICY files_lock ON dispatch.dispatch_events FOR UPDATE TO file_receiver USING (origin='local' AND (queue='files' OR queue IN (SELECT family FROM dispatch.routes WHERE origin='local'))) WITH CHECK (false);
        INSERT INTO dispatch.dispatch_owner(origin) VALUES('local') ON CONFLICT DO NOTHING;
        """;
}
