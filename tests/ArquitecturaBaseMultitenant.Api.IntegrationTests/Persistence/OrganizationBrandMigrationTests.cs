using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>Comprueba la vuelta atrás sin marca y la negativa a perder datos incluso bajo RLS forzada.</summary>
public sealed class OrganizationBrandMigrationTests
{
    [Fact]
    public async Task Down_drops_empty_tables_but_refuses_to_lose_a_saved_brand()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, migration => migration.EndsWith("_OrganizationBrands", StringComparison.Ordinal));
        Assert.True(index > 0);

        var up = migrator.GenerateScript(migrations[index - 1], migrations[index], MigrationsSqlGenerationOptions.Idempotent);
        var down = migrator.GenerateScript(migrations[index], migrations[index - 1]);
        Assert.Contains("FORCE ROW LEVEL SECURITY", up, StringComparison.Ordinal);
        Assert.Contains("IN ACCESS EXCLUSIVE MODE", down, StringComparison.Ordinal);
        Assert.Contains("RAISE EXCEPTION", down, StringComparison.Ordinal);

        await migrator.MigrateAsync(migrations[index - 1], ct);
        Assert.Equal(0, await CountTablesAsync());
        await migrator.MigrateAsync(migrations[index], ct);
        Assert.Equal(2, await CountTablesAsync());
        await using (await AuditChannelOnOldSchema.AddAsync(isolated, ct))
        {
            var (tenantId, user) = await OrganizationBrandFixture.CreateAsync(isolated.Services, ct);
            await OrganizationBrandFixture.SaveAsync(isolated.Services, tenantId, 0, "#121212", ct, user);
        }

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(migrations[index - 1], ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.Equal(2, await CountTablesAsync());

        Task<int> CountTablesAsync() => db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM pg_class
            WHERE relnamespace = 'tenant'::regnamespace AND relname IN ('OrganizationBrands', 'OrganizationBrandRevisions')
              AND relrowsecurity AND relforcerowsecurity
              AND has_table_privilege('mt_app', oid, 'SELECT')
              AND has_table_privilege('mt_app', oid, 'INSERT')
              AND has_table_privilege('mt_app', oid, 'UPDATE')
              AND has_table_privilege('mt_app', oid, 'DELETE')
            """).SingleAsync(ct);
    }
}
