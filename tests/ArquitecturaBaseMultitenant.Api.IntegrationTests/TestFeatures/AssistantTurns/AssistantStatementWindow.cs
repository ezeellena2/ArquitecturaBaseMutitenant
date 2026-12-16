using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;

// Sólo para la variante explícita con PostgreSQL descartable propio. El control entra como superusuario.
// El servidor sólo devuelve categorías y agregados. Nunca se exportan consultas, parámetros ni identificadores.
internal sealed class AssistantStatementWindow(ApiFactory app) : IAsyncDisposable
{
    internal NpgsqlDataSource Control { get; } = NpgsqlDataSource.Create(
        new NpgsqlConnectionStringBuilder(app.BootstrapConnectionString) { Database = app.DatabaseName }.ConnectionString);

    internal async Task InstallAsync(CancellationToken ct)
    {
        await using var setup = Control.CreateCommand("CREATE EXTENSION pg_stat_statements");
        await setup.ExecuteNonQueryAsync(ct);
    }

    internal async Task ResetAsync(CancellationToken ct)
    {
        await using var reset = Control.CreateCommand("SELECT pg_stat_statements_reset()");
        await reset.ExecuteNonQueryAsync(ct);
    }

    internal async Task ReportAsync(string label, bool turn, CancellationToken ct)
    {
        await using var read = Control.CreateCommand("""
            WITH sampled AS (
              SELECT CASE rolname WHEN 'mt_app' THEN 'app' WHEN 'file_publisher' THEN 'publisher'
                         WHEN 'file_receiver' THEN 'receiver' ELSE 'otro' END AS role,
                     CASE WHEN query ~* '^(BEGIN|COMMIT|ROLLBACK|SAVEPOINT|RELEASE)' THEN 'transaccion'
                          WHEN query ~* '^(DISCARD|RESET|UNLISTEN|CLOSE|SET SESSION AUTHORIZATION|SELECT pg_advisory_unlock_all)' THEN 'pool'
                          WHEN query LIKE '%set_config(%' THEN 'sesion'
                          WHEN query LIKE '%CacheTagVersions%' THEN 'versiones'
                          WHEN query LIKE '%AssistantNoticeAcceptances%' THEN 'aviso'
                          WHEN query LIKE '%UserTenantAccesses%' AND query LIKE '%AspNetUsers%' THEN 'sesionActiva'
                          WHEN query LIKE '%UserTenantAccesses%' THEN 'membresia'
                          WHEN query LIKE '%AspNetUsers%' AND query LIKE '%OperatorInvitationExpiresAtUtc%' THEN 'perfil'
                          WHEN query LIKE '%AspNetUsers%' AND query LIKE '%DeletionLeaseId%' AND query LIKE '%FOR SHARE%' THEN 'privacidadLock'
                          WHEN query LIKE '%AspNetUsers%' AND query LIKE '%DeletionLeaseId%' THEN 'privacidad'
                          WHEN query LIKE '%AspNetUsers%' AND query LIKE '%"Status"%' THEN 'estado'
                          WHEN query LIKE '%AspNetUsers%' THEN 'cuenta'
                          WHEN query LIKE '%"Tenants"%' THEN 'organizacion'
                          WHEN query LIKE '%AssistantTurnWork%' THEN 'trabajo'
                          WHEN query LIKE '%AssistantTurns%' THEN 'turno'
                          WHEN query LIKE '%AssistantBinding%' THEN 'vinculo'
                          WHEN query LIKE '%AssistantConversation%' THEN 'conversacion'
                          WHEN query LIKE '%AssistantMessage%' THEN 'mensaje'
                          WHEN query LIKE '%Assistant%' THEN 'otroIA'
                          WHEN query LIKE '%dispatch.%' THEN 'transporte'
                          WHEN query LIKE '%pg_advisory%' THEN 'lock'
                          WHEN query LIKE '%Idempotenc%' THEN 'idempotencia'
                          WHEN query ILIKE '%wolverine%' THEN 'wolverine'
                          ELSE 'otros' END AS category,
                     CASE WHEN query ~* '^\s*SELECT' THEN 'select'
                          WHEN query ~* '^\s*(INSERT|UPDATE|DELETE|MERGE)' THEN 'dml' ELSE 'otro' END AS kind,
                     calls, total_exec_time, wal_bytes, shared_blks_hit, shared_blks_read, rows
              FROM pg_stat_statements s JOIN pg_roles r ON s.userid=r.oid
              WHERE dbid=(SELECT oid FROM pg_database WHERE datname=current_database())
                AND toplevel AND userid <> current_user::regrole
            )
            SELECT role, category, kind, sum(calls)::bigint, sum(total_exec_time),
                   sum(wal_bytes)::bigint, sum(shared_blks_hit)::bigint, sum(shared_blks_read)::bigint, sum(rows)::bigint
            FROM sampled GROUP BY 1,2,3 ORDER BY 1,2,3
            """);
        await using var rows = await read.ExecuteReaderAsync(ct);
        var counts = new Dictionary<string, long>();
        long total = 0, selects = 0, writes = 0, wal = 0, hits = 0, reads = 0;
        long pool = 0, transactions = 0, wolverine = 0, session = 0;
        double ms = 0;
        while (await rows.ReadAsync(ct))
        {
            var role = rows.GetString(0);
            var category = rows.GetString(1);
            var kind = rows.GetString(2);
            var calls = rows.GetInt64(3);
            counts[role] = counts.GetValueOrDefault(role) + calls;
            total += calls;
            if (category == "pool") pool += calls;
            if (category == "transaccion") transactions += calls;
            if (category == "wolverine") wolverine += calls;
            if (category == "sesion") session += calls;
            if (kind == "select") selects += calls;
            if (kind == "dml") writes += calls;
            ms += rows.GetDouble(4);
            wal += rows.GetInt64(5);
            hits += rows.GetInt64(6);
            reads += rows.GetInt64(7);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"PGDET {label} {role} {category} {kind} n={calls} ms={rows.GetDouble(4):F3} filas={rows[8]}");
        }
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"PGTOTAL {label} n={total} select={selects} dml={writes} ms={ms:F2} wal={wal} hits={hits} reads={reads}");
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"PGGRUPOS {label} pool={pool} tx={transactions} wolverine={wolverine} sesion={session} " +
            $"resto={total - pool - transactions - wolverine - session}");
        if (!turn) return;
        foreach (var role in new[] { "app", "publisher", "receiver" }) Assert.True(counts.GetValueOrDefault(role) > 0, role);
    }

    public ValueTask DisposeAsync() => Control.DisposeAsync();
}
