using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppTemplateOperationsMigrationTests
{
    [Fact]
    public async Task Rollback_preserves_legacy_rows_and_refuses_to_lose_an_operation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory { ManualDispatch = true };
        await factory.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppTemplateOperations", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        var current = migrations[index];
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(previous, ct);

        var id = Guid.CreateVersion7();
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO identity."WhatsAppTemplateStates"
                ("Id", "WabaId", "MetaName", "MetaLanguage", "Status", "Category", "UpdatedAtUtc")
            VALUES ({id}, '123', 'aviso', 'es_AR', 'Pending', 'Utility', {nowUtc})
            """, ct);
        await migrator.MigrateAsync(current, ct);
        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(current, ct);
        Assert.Equal(1, await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE identity."WhatsAppTemplateStates" SET "OperationId" = {Guid.CreateVersion7()}
            WHERE "Id" = {id} AND "SourceTemplateId" IS NULL
            """, ct));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Contains("cannot be reverted with template operations", refused.MessageText);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
