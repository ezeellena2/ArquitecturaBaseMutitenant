using Npgsql;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed class AssistantBudgetDeliveriesMigrationTests
{
    [Fact]
    public async Task Budget_deliveries_can_be_applied_reverted_and_applied_again()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory { ManualDispatch = true };
        await factory.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        Assert.False(db.Database.HasPendingModelChanges());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_AssistantBudgetDeliveries", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        var current = migrations[index + 1];
        Assert.EndsWith("_AssistantBudgetPending", current, StringComparison.Ordinal);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(previous, ct);

        Assert.False(await InstalledAsync());
        await migrator.MigrateAsync(current, ct);
        Assert.True(await InstalledAsync());
        await migrator.MigrateAsync(previous, ct);
        Assert.False(await InstalledAsync());
        await migrator.MigrateAsync(current, ct);
        Assert.True(await InstalledAsync());

        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        // Una versión que desconoce ExpiredAtUtc puede seguir insertando. Solo dos siguen pendientes.
        await using var seed = new NpgsqlCommand("""
            INSERT INTO platform."AssistantBudgetAlerts"
                ("Id","OrganizationId","MonthId","Funding","Threshold","UsedAmount","UsedCurrency","BudgetAmount","BudgetCurrency","EnqueuedAtUtc")
            SELECT gen_random_uuid(),gen_random_uuid(),gen_random_uuid(),'OwnKey',80,8,'USD',10,'USD',
                CASE WHEN n > 2 THEN CURRENT_TIMESTAMP END FROM generate_series(1,10000) n;
            ANALYZE platform."AssistantBudgetAlerts";
            """, connection);
        await seed.ExecuteNonQueryAsync(ct);
        await using var plan = new NpgsqlCommand("""
            EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON)
            SELECT "Id", "MonthId" FROM platform."AssistantBudgetAlerts" WHERE "EnqueuedAtUtc" IS NULL
                AND "ExpiredAtUtc" IS NULL ORDER BY "Id" LIMIT 100
            """, connection);
        Assert.Contains("IX_AssistantBudgetAlerts_Pending", Assert.IsType<string>(await plan.ExecuteScalarAsync(ct)), StringComparison.Ordinal);
        await using var close = new NpgsqlCommand("""
            UPDATE platform."AssistantBudgetAlerts" SET "ExpiredAtUtc" = CURRENT_TIMESTAMP WHERE "EnqueuedAtUtc" IS NULL
            """, connection);
        Assert.Equal(2, await close.ExecuteNonQueryAsync(ct));
        var refusal = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refusal.SqlState);
        Assert.Contains(migrations[index], await db.Database.GetAppliedMigrationsAsync(ct));
        await migrator.MigrateAsync(current, ct);
        Assert.True(await InstalledAsync());

        Task<bool> InstalledAsync() => db.Database.SqlQuery<bool>($"""
            SELECT pg_catalog.to_regclass('platform."IX_AssistantBudgetAlerts_Pending"') IS NOT NULL AS "Value"
            """).SingleAsync(ct);
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
