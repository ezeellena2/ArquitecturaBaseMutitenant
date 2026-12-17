using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed class AssistantDocumentWorkResultMigrationTests
{
    [Fact]
    public async Task Rollback_blocks_with_a_pending_document_receipt_and_preserves_forced_rls()
    {
        const string current = "20261212222301_AssistantDocumentWorkResult";
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory { ManualDispatch = true };
        await factory.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(current, ct);
        var previous = db.Database.GetMigrations().TakeWhile(id => id != current).Last();
        var tenant = Guid.CreateVersion7();
        var operation = Guid.CreateVersion7();
        var expiry = TimeProvider.System.GetUtcNow().UtcDateTime.AddHours(1);
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {tenant.ToString("D")}, true)", ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
                VALUES ({tenant}, 'Recuperación de lectura', 'Business', 'Active', 'Platform');
                INSERT INTO tenant."AssistantDocumentWorkResults" ("TenantId", "Id", "ProtectedResult", "ExpiresAtUtc")
                VALUES ({tenant}, {operation}, {new byte[] { 1, 2, 3 }}, {expiry});
                """, ct);
            await transaction.CommitAsync(ct);
        }

        var blocked = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, blocked.SqlState);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT relrowsecurity AND relforcerowsecurity AS "Value"
            FROM pg_class WHERE oid = 'tenant."AssistantDocumentWorkResults"'::regclass
            """).SingleAsync(ct));

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {tenant.ToString("D")}, true)", ct);
            var removed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM tenant."AssistantDocumentWorkResults" WHERE "TenantId" = {tenant} AND "Id" = {operation}
                """, ct);
            Assert.Equal(1, removed);
            await transaction.CommitAsync(ct);
        }

        await migrator.MigrateAsync(previous, ct);

        Assert.DoesNotContain(current, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT to_regclass('tenant."AssistantDocumentWorkResults"') IS NULL AS "Value"
            """).SingleAsync(ct));
    }
}
