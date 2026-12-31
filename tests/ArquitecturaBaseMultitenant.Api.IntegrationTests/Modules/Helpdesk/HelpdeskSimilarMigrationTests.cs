using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>La búsqueda se agrega sobre pedidos previos y se puede quitar sin perder el historial ni el permiso de W2.</summary>
public sealed class HelpdeskSimilarMigrationTests
{
    private const string Index = "IX_HelpdeskRequests_Similar";
    private const string ScopeIndex = Index + "Scope";

    [Fact]
    public async Task Similar_search_upgrades_existing_requests_and_rolls_back_only_the_index()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var db = new DesignTimeApplicationDbContextFactory().CreateDbContext([]);
        db.Database.SetConnectionString(isolated.AdminConnectionString);
        Assert.False(db.Database.HasPendingModelChanges());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_HelpdeskSimilarSearch", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        Assert.EndsWith("_WhatsAppMemberAssistantAccess", previous);
        await migrator.MigrateAsync(previous, ct);
        var tenant = Guid.CreateVersion7();
        await SeedAsync(db, tenant, ct);
        var installed = db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
                WHERE i.indrelid = 'tenant."HelpdeskRequests"'::regclass AND c.relname = {Index}
                AND i.indisvalid AND pg_get_indexdef(i.indexrelid) LIKE '%USING gin%to_tsvector%') AS "Value"
            """);
        Assert.False(await installed.SingleAsync(ct));
        await migrator.MigrateAsync(migrations[index], ct);
        Assert.True(await installed.SingleAsync(ct));
        await CheckExpressionAsync(isolated.AdminConnectionString, tenant, ct);
        await ReduceCandidatesAsync(db, tenant, ct);
        await CheckPlanAsync(isolated.RuntimeConnectionString, tenant, ct);
        await migrator.MigrateAsync(previous, ct);
        Assert.False(await installed.SingleAsync(ct));
        Assert.False(await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT FROM pg_class WHERE relname = {ScopeIndex}) AS "Value"
            """).SingleAsync(ct));
        Assert.Contains(previous, await db.Database.GetAppliedMigrationsAsync(ct));
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id', {tenant.ToString()}, true)", ct);
        Assert.Equal(10000, await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM tenant."HelpdeskRequests" WHERE "TenantId" = {tenant}
            """).SingleAsync(ct));
    }

    private static async Task SeedAsync(ApplicationDbContext db, Guid tenant, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
            VALUES ({tenant}, 'Pedidos de ejemplo', 'Business', 'Active', 'SelfService');
            SELECT set_config('app.tenant_id', {tenant.ToString()}, true);
            INSERT INTO tenant."HelpdeskRequests" ("TenantId","Id","AuthorId","AuthorPeriodId","Origin","Type",
                "Title","Description","Visibility","Status","CreatedAtUtc","StatusChangedAtUtc","LastChangedAtUtc",
                "DeliveryState","Attempts","Revision")
            SELECT {tenant},gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),'Web','Problem',
                'Caso ' || n, CASE WHEN n = 5 THEN 'Cálculo mensual' ELSE 'Detalle' END, 'Shared','Received',
                CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,CURRENT_TIMESTAMP,'Pending',0,1
            FROM generate_series(1,10000) n;
            ANALYZE tenant."HelpdeskRequests";
            """, ct);
        await transaction.CommitAsync(ct);
    }

    // Control de la expresión GIN en una copia efímera con los índices reales, sin modificar las políticas de la tabla.
    private static async Task CheckExpressionAsync(string connectionString, Guid tenant, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var copy = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @tenant, true);
            CREATE TEMP TABLE similar_probe (LIKE tenant."HelpdeskRequests" INCLUDING ALL) ON COMMIT DROP;
            INSERT INTO similar_probe SELECT * FROM tenant."HelpdeskRequests";
            ANALYZE similar_probe;
            """, connection, transaction);
        copy.Parameters.AddWithValue("tenant", tenant.ToString());
        await copy.ExecuteNonQueryAsync(ct);
        await using var command = new NpgsqlCommand("""
            EXPLAIN (ANALYZE, FORMAT JSON) SELECT "Id" FROM similar_probe
            WHERE to_tsvector('simple', public.f_unaccent(lower("Title" || ' ' || "Description")))
                @@ to_tsquery('simple', public.f_unaccent(@prefix))
            """, connection, transaction);
        command.Parameters.AddWithValue("prefix", "calcu:*");
        var explanation = Assert.IsType<string>(await command.ExecuteScalarAsync(ct));
        Assert.Contains("Bitmap Index Scan", explanation, StringComparison.Ordinal);
        Assert.Contains("Index Cond", explanation, StringComparison.Ordinal);
    }

    private static async Task ReduceCandidatesAsync(ApplicationDbContext db, Guid tenant, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"""
            SELECT set_config('app.tenant_id', {tenant.ToString()}, true);
            UPDATE tenant."HelpdeskRequests" SET "Visibility" = 'Private' WHERE split_part("Title", ' ', 2)::int > 5000;
            UPDATE tenant."HelpdeskRequests" SET "Status" = 'Resolved' WHERE split_part("Title", ' ', 2)::int BETWEEN 101 AND 5000;
            ANALYZE tenant."HelpdeskRequests";
            """, ct);
        await transaction.CommitAsync(ct);
    }

    private static async Task CheckPlanAsync(string connectionString, Guid tenant, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var scope = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, true)", connection, transaction);
        scope.Parameters.AddWithValue("tenant", tenant.ToString());
        await scope.ExecuteNonQueryAsync(ct);
        await using var plan = new NpgsqlCommand("""
            EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON)
            SELECT "Id" FROM tenant."HelpdeskRequests"
            WHERE "TenantId" = @tenant AND "Status" IN ('Received', 'InProgress') AND "Visibility" = 'Shared'
            AND "Origin" IN ('Web', 'Assistant', 'WhatsApp')
            AND to_tsvector('simple', public.f_unaccent(lower("Title" || ' ' || "Description")))
                @@ to_tsquery('simple', public.f_unaccent(@prefix))
            ORDER BY ts_rank(to_tsvector('simple', public.f_unaccent(lower("Title" || ' ' || "Description"))),
                to_tsquery('simple',public.f_unaccent(@prefix))) DESC, "CreatedAtUtc" DESC, "Id" DESC
            LIMIT 3
            """, connection, transaction);
        plan.Parameters.AddWithValue("tenant", tenant);
        plan.Parameters.AddWithValue("prefix", "calcu:*");
        var explanation = Assert.IsType<string>(await plan.ExecuteScalarAsync(ct));
        using var parsed = JsonDocument.Parse(explanation);
        Assert.Equal(1, parsed.RootElement[0].GetProperty("Plan").GetProperty("Actual Rows").GetDouble());
        Assert.True(explanation.Contains(ScopeIndex, StringComparison.Ordinal), explanation);
        Assert.DoesNotContain("Seq Scan", explanation, StringComparison.Ordinal);
    }
}
