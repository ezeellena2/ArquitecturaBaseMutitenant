using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Npgsql;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Prepara solo los recursos locales de Aspire. El corte inicial es explícito y respeta las reversiones.</summary>
internal static class DispatchDevelopment
{
    internal static async Task PrepareAsync(RabbitMqDispatchSettings settings, IConfiguration configuration,
        IEnumerable<string> queues, LocalQueueCutover? cutover, CancellationToken ct)
    {
        var names = queues.Distinct(StringComparer.Ordinal).ToArray();
        var publisher = new NpgsqlConnectionStringBuilder(settings.Publisher);
        var receiver = new NpgsqlConnectionStringBuilder(settings.Receiver);
        var bootstrap = new NpgsqlConnectionStringBuilder(configuration.GetConnectionString("postgres-bootstrap"));
        if (settings.Origin != "local" || bootstrap.Host is not ("localhost" or "127.0.0.1") ||
            bootstrap.Host != publisher.Host || bootstrap.Port != publisher.Port ||
            settings.Broker.HostName is not ("localhost" or "127.0.0.1") ||
            string.IsNullOrWhiteSpace(publisher.Password) || string.IsNullOrWhiteSpace(receiver.Password))
            throw new InvalidOperationException("RabbitMQ dispatch bootstrap requires local Aspire resources.");

        // Los roles son comunes al servidor. Un advisory lock en la base de cada aplicación
        // no coordina dos arranques de bases distintas que alteran el mismo rol.
        bootstrap.Pooling = false;
        await ConfigureAsync(bootstrap.ConnectionString, async db =>
        {
            await DatabaseBootstrapExtensions.EnsureRoleAsync(db, "file_publisher", publisher.Password, ct);
            await DatabaseBootstrapExtensions.EnsureRoleAsync(db, "file_receiver", receiver.Password, ct);
        }, ct);

        bootstrap.Database = publisher.Database;
        await ConfigureAsync(bootstrap.ConnectionString, async db =>
        {
            await using var prepare = new NpgsqlCommand(Grants, db);
            await prepare.ExecuteNonQueryAsync(ct);
        }, ct);

        await using var connection = await settings.Broker.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: ct);
        foreach (var queue in names)
        {
            await channel.QueueDeclareAsync("failed." + queue, true, false, false,
                new Dictionary<string, object?> { ["x-queue-type"] = "quorum" }, cancellationToken: ct);
            await DeclareAsync(channel, "dispatch." + queue, queue, ct);
        }

        if (configuration.GetValue<bool>("FileDispatch:LocalCutover"))
        {
            await settings.VerifyOriginAsync(ct);
            await ConfigureAsync(bootstrap.ConnectionString, async db =>
            {
                await ActivateAsync(db, names, ct);
                await (cutover ?? throw new InvalidOperationException("Missing local listener plan.")).InspectAsync(db, ct);
            }, ct);
        }
    }

    internal static Task DeclareAsync(IChannel channel, string route, string queue, CancellationToken ct) =>
        channel.QueueDeclareAsync(route, true, false, false, new Dictionary<string, object?>
        {
            ["x-queue-type"] = "quorum",
            ["x-overflow"] = "reject-publish",
            ["x-dead-letter-exchange"] = "",
            ["x-dead-letter-routing-key"] = "failed." + queue,
            ["x-dead-letter-strategy"] = "at-least-once"
        }, cancellationToken: ct);

    internal static async Task RecoverAsync(string publisher, IEnumerable<ILocalDispatchRecovery> recoveries, CancellationToken ct)
    {
        // Solo al arrancar. Una sesión directa por copia serializa los descubrimientos del mismo origen.
        // Se cierra también ante una falla. No se mantiene abierta durante el consumo de los avisos.
        await using var db = DatabaseConnections.ForRoleValidation(publisher);
        await db.OpenAsync(ct);
        await using var gate = new NpgsqlCommand("SELECT pg_advisory_lock(hashtextextended('dispatch:local:recovery',0))", db);
        await gate.ExecuteNonQueryAsync(ct);
        foreach (var recovery in recoveries)
            await recovery.RecoverAsync(ct);
    }

    // El broker se prepara entre las dos operaciones, sin retener conexiones ni bloqueos de PostgreSQL.
    private static async Task ConfigureAsync(string connection, Func<NpgsqlConnection, Task> configure, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        await using var gate = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended('dispatch:setup',0))", db);
        await gate.ExecuteNonQueryAsync(ct);
        await configure(db);
        await tx.CommitAsync(ct);
    }

    private static async Task ActivateAsync(NpgsqlConnection db, string[] names, CancellationToken ct)
    {
        // Solo la generación inicial sin dueño. Un segundo arranque no cambia una reversión manual.
        await using var gate = new NpgsqlCommand("SET LOCAL lock_timeout = '5s'", db);
        await gate.ExecuteNonQueryAsync(ct);
        await using var activate = new NpgsqlCommand("""
            UPDATE dispatch.routes SET generation=generation+1, origin='local', rabbit=true
            WHERE family=ANY($1) AND generation=1 AND origin IS NULL AND NOT rabbit
            """, db);
        activate.Parameters.AddWithValue(names);
        await activate.ExecuteNonQueryAsync(ct);
        await using var check = new NpgsqlCommand("""
            SELECT count(*) FROM dispatch.routes WHERE family=ANY($1) AND origin='local'
            """, db);
        check.Parameters.AddWithValue(names);
        if (await check.ExecuteScalarAsync(ct) is not long count || count != names.Length)
            throw new InvalidOperationException("Missing local queue route or incompatible owner.");
    }

    private const string Grants = """
        -- Si muere el suplente en pg_advisory_lock, PostgreSQL en Linux detecta el cierre del socket
        -- sin esperar a que el titular libere el lugar. Solo para el publicador de esta base local.
        DO $setup$
        BEGIN
            EXECUTE format('ALTER ROLE file_publisher IN DATABASE %I SET client_connection_check_interval = ''30s''', current_database());
        END
        $setup$;
        GRANT USAGE ON SCHEMA dispatch TO file_publisher, file_receiver;
        GRANT SELECT ON dispatch.dispatch_owner TO file_publisher, file_receiver;
        GRANT SELECT(rabbit) ON dispatch.routes TO file_publisher;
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
