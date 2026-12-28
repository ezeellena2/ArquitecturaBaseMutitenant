using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using NpgsqlTypes;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>El alta y la reversión de las rutas de exportación conservan otras rutas y los mensajes pendientes.</summary>
public sealed class DataExportRouteMigrationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Export_contracts_only_run_in_their_global_queue_and_survive_the_round_trip()
    {
        await using var isolated = ApiFactory.WithOwnServer();
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_PersonalDataExports", StringComparison.Ordinal));
        Assert.True(index > 0);
        await migrator.MigrateAsync(migrations[index], Ct);
        await using var admin = NpgsqlDataSource.Create(isolated.AdminConnectionString);
        await using var runtime = NpgsqlDataSource.Create(isolated.RuntimeConnectionString);
        await using (var activate = admin.CreateCommand("""
            INSERT INTO dispatch.dispatch_owner(origin) VALUES ('local') ON CONFLICT DO NOTHING;
            UPDATE dispatch.routes SET generation = generation + 1, rabbit = true, origin = 'local' WHERE family IN ('work', 'files', 'whatsapp')
            """)) await activate.ExecuteNonQueryAsync(Ct);

        (string Queue, string Contract)[] routes = [("files", "identity.prepare-data-export"), ("work", "identity.expire-data-export")];
        var exportId = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        foreach (var (queue, contract) in routes)
        {
            Assert.True(await RouteAsync(runtime, queue, contract, exportId, tenant, null));
            await RejectAsync("Invalid dispatch scope", queue, contract, tenant);
            await RejectAsync("Invalid queue contract", queue == "files" ? "work" : "files", contract, null);
        }

        await migrator.MigrateAsync(migrations[index - 1], Ct);
        foreach (var (queue, contract) in routes)
            await RejectAsync("Invalid queue contract", queue, contract, null);
        Assert.True(await RouteAsync(runtime, "work", "identity.process-account-deletion", exportId, tenant, null));
        Assert.True(await RouteAsync(runtime, "whatsapp", "whatsapp.recheck-broadcasts", exportId, tenant, null));
        await migrator.MigrateAsync(migrations[index], Ct);
        await using var pending = admin.CreateCommand("""
            SELECT count(*) FROM dispatch.dispatch_events WHERE contract = ANY($1) AND published_at IS NULL
                AND tenant_id IS NULL AND delivery_at IS NOT NULL AND (convert_from(payload, 'UTF8')::jsonb->>'ExportId')::uuid = $2
            """);
        pending.Parameters.AddWithValue(routes.Select(route => route.Contract).ToArray());
        pending.Parameters.AddWithValue(exportId);
        Assert.Equal(2L, await pending.ExecuteScalarAsync(Ct));
        foreach (var (queue, contract) in routes)
            Assert.True(await RouteAsync(runtime, queue, contract, exportId, null, null));

        await using var grants = runtime.CreateCommand("""
            SELECT bool_and(has_table_privilege(current_user, 'platform."DataExports"', permission))
            FROM unnest(ARRAY['SELECT','INSERT','UPDATE','DELETE']) AS permissions(permission)
            """);
        Assert.True(Assert.IsType<bool>(await grants.ExecuteScalarAsync(Ct)));
        await AssertRollbackProtectsExportsAsync(admin, migrator, migrations[index - 1]);

        async Task RejectAsync(string error, string family, string contract, Guid? scope)
        {
            var rejection = await Assert.ThrowsAsync<PostgresException>(() => RouteAsync(runtime, family, contract, exportId, tenant, scope));
            Assert.Contains(error, rejection.MessageText, StringComparison.Ordinal);
        }
    }

    private static async Task AssertRollbackProtectsExportsAsync(NpgsqlDataSource admin, IMigrator migrator, string before)
    {
        await using var seed = admin.CreateCommand("""
            WITH account AS (
                INSERT INTO identity."AspNetUsers" ("Id", "Status", "Culture", "TimeZoneId", "ProfileVersion", "IsPlatformOperator",
                    "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                VALUES (gen_random_uuid(), 'Active', 'es-AR', 'UTC', 0, false, false, false, false, false, 0)
                RETURNING "Id")
            INSERT INTO platform."DataExports" ("Id", "UserId", "State", "RequestedAtUtc")
            SELECT gen_random_uuid(), "Id", 'Queued', now() FROM account
            """);
        Assert.Equal(1, await seed.ExecuteNonQueryAsync(Ct));
        var error = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, Ct));
        Assert.Contains("Personal data exports", error.MessageText, StringComparison.Ordinal);
        await using var read = admin.CreateCommand("""SELECT count(*) FROM platform."DataExports" """);
        Assert.Equal(1L, await read.ExecuteScalarAsync(Ct));
    }

    private static async Task<bool> RouteAsync(NpgsqlDataSource runtime, string family, string contract, Guid exportId, Guid? caller, Guid? scope)
    {
        await using var command = runtime.CreateCommand("""
            WITH caller AS MATERIALIZED (SELECT set_config('app.tenant_id', $1, true))
            SELECT messaging.route_message($2, $3, $4, convert_to(jsonb_build_object('TenantId', $4, 'ExportId', $5)::text, 'UTF8'), interval '2 days')
            FROM caller
            """);
        command.Parameters.AddWithValue(caller?.ToString() ?? string.Empty);
        command.Parameters.AddWithValue(family);
        command.Parameters.AddWithValue(contract);
        command.Parameters.Add(new NpgsqlParameter { Value = (object?)scope ?? DBNull.Value, NpgsqlDbType = NpgsqlDbType.Uuid });
        command.Parameters.AddWithValue(exportId);
        return Assert.IsType<bool>(await command.ExecuteScalarAsync(Ct));
    }
}
