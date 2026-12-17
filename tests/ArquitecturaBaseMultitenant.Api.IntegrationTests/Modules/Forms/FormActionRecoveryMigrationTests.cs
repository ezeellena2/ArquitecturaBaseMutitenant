using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class FormActionRecoveryMigrationTests
{
    [Fact]
    public async Task Paged_discovery_coexists_with_the_previous_version_and_can_roll_back()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_FormActionRecoveryPages", StringComparison.Ordinal));
        Assert.True(index > 0);
        await using var runtime = await RuntimeRoleConnection.OpenAsync(isolated.RuntimeConnectionString, null, ct);

        await migrator.MigrateAsync(migrations[index - 1], ct);
        await CheckAsync(runtime, false, ct);
        await migrator.MigrateAsync(migrations[index], ct);
        await CheckAsync(runtime, true, ct);
        await migrator.MigrateAsync(migrations[index - 1], ct);
        await CheckAsync(runtime, false, ct);
        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private static async Task CheckAsync(NpgsqlConnection runtime, bool paged, CancellationToken ct)
    {
        await using var older = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM tenant.list_organizations_with_pending_form_actions(now(),now(),'{}'::smallint[],100))
                 + (SELECT count(*) FROM tenant.list_organizations_with_due_form_actions(now(),now(),100))
            """, runtime);
        Assert.Equal(0L, await older.ExecuteScalarAsync(ct));
        await using var newer = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM tenant.list_organizations_with_pending_form_actions(now(),now(),'{}'::smallint[],$1,100))
                 + (SELECT count(*) FROM tenant.list_organizations_with_due_form_actions(now(),now(),$1,100))
            """, runtime);
        newer.Parameters.AddWithValue(Guid.Empty);
        if (paged) Assert.Equal(0L, await newer.ExecuteScalarAsync(ct));
        else
        {
            var absent = await Assert.ThrowsAsync<PostgresException>(() => newer.ExecuteScalarAsync(ct));
            Assert.Equal(PostgresErrorCodes.UndefinedFunction, absent.SqlState);
        }
    }
}
