using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class PublishedRereadVersionMigrationTests
{
    [Fact]
    public async Task Rollback_cannot_remove_the_marker_that_prevents_a_second_paid_read()
    {
        const string previous = "20261217182056_DispatchWorkSignalIndex";
        const string current = "20261217190057_PublishedRereadVersion";
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new TenantContext());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(current, ct);
        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(current, ct);

        var tenant = Guid.CreateVersion7();
        var file = Guid.CreateVersion7();
        var version = Guid.CreateVersion7();
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {tenant.ToString("D")}, true)", ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
                VALUES ({tenant}, 'Relectura', 'Business', 'Active', 'Platform');
                INSERT INTO tenant."StoredFiles" ("TenantId", "Id", "Use", "StorageKey", "FileName", "MediaType", "ByteLength", "Sha256", "CreatedAtUtc")
                VALUES ({tenant}, {file}, 'forms:document', {file.ToString("N")}, {new byte[] { 0 }}, 'application/pdf', 1, {new string('a', 64)}, {nowUtc});
                INSERT INTO tenant."FormDocuments" ("TenantId", "Id", "FileId", "SourceMessageId", "ConversationId", "Inbox",
                    "ReceivedAtUtc", "LastChangedAtUtc", "State", "LastPublishedRereadVersionId")
                VALUES ({tenant}, {Guid.CreateVersion7()}, {file}, {Guid.CreateVersion7()}, {Guid.CreateVersion7()},
                    'Internal', {nowUtc}, {nowUtc}, 'Unclassified', {version});
                """, ct);
            await transaction.CommitAsync(ct);
        }

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT relforcerowsecurity AS "Value" FROM pg_class WHERE oid = 'tenant."FormDocuments"'::regclass
            """).SingleAsync(ct));
    }
}
