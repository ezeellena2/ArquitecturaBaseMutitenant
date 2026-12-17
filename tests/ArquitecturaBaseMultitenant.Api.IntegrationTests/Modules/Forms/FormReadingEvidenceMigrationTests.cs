using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class FormReadingEvidenceMigrationTests
{
    [Fact]
    public async Task Rollback_preserves_sealed_field_ids_and_leaves_rls_and_the_index_intact()
    {
        const string previous = "20261212145202_DiscoverDueFormDocuments";
        const string current = "20261212145203_FormReadingEvidence";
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
        var document = Guid.CreateVersion7();
        var file = Guid.CreateVersion7();
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.tenant_id', {tenant.ToString("D")}, true)", ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO platform."Tenants" ("Id", "Name", "Kind", "Status", "RegistrationSource")
                VALUES ({tenant}, 'Evidencia de lectura', 'Business', 'Active', 'Platform');
                INSERT INTO tenant."StoredFiles" ("TenantId", "Id", "Use", "StorageKey", "FileName", "MediaType", "ByteLength", "Sha256", "CreatedAtUtc")
                VALUES ({tenant}, {file}, 'forms:document', {file.ToString("N")}, {new byte[] { 0 }}, 'application/pdf', 1, {new string('a', 64)}, {nowUtc});
                INSERT INTO tenant."FormDocuments" ("TenantId", "Id", "FileId", "SourceMessageId", "ConversationId", "Inbox",
                    "ReceivedAtUtc", "LastChangedAtUtc", "State", "ReadFieldIds")
                VALUES ({tenant}, {document}, {file}, {Guid.CreateVersion7()}, {Guid.CreateVersion7()}, 'Internal', {nowUtc}, {nowUtc}, 'Confirmed', {new[] { Guid.CreateVersion7() }});
                """, ct);
            await transaction.CommitAsync(ct);
        }

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        var intact = await db.Database.SqlQuery<bool>($"""
            SELECT (SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant."FormDocuments"'::regclass)
                AND (SELECT indisvalid FROM pg_index WHERE indexrelid = 'tenant."IX_FormDocuments_ReadingEvidence"'::regclass) AS "Value"
            """).SingleAsync(ct);
        Assert.True(intact);
    }
}
