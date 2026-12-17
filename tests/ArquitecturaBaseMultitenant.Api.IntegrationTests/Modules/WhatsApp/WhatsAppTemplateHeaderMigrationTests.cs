using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppTemplateHeaderMigrationTests
{
    [Fact]
    public async Task Keeps_old_templates_and_refuses_rollback_once_a_document_header_is_recorded()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory { ManualDispatch = true };
        await factory.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppTemplateHeader", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        var current = migrations[index];
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(previous, ct);

        var id = Guid.CreateVersion7();
        var nowUtc = TimeProvider.System.GetUtcNow().UtcDateTime;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform."PlatformWhatsAppTemplates"
                ("Id", "Variables", "Name", "MetaName", "Language", "MetaLanguage", "Category", "Body", "CreatedAtUtc")
            VALUES ({id}, '[]'::jsonb, 'Consulta anterior', 'consulta_anterior', 'es-AR', 'es_AR', 'Utility', 'Consulta', {nowUtc})
            """, ct);

        await migrator.MigrateAsync(current, ct);
        await AssertLegacyTemplateAsync();
        await migrator.MigrateAsync(previous, ct);
        await migrator.MigrateAsync(current, ct);
        await AssertLegacyTemplateAsync();

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO identity."WhatsAppTemplateStates"
                ("Id", "WabaId", "MetaName", "MetaLanguage", "Status", "Category", "HeaderFormat", "UpdatedAtUtc")
            VALUES ({Guid.CreateVersion7()}, '123', 'comprobante', 'es_AR', 'Approved', 'Utility', 'Document', {nowUtc})
            """, ct);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Contains("cannot be reverted with document templates", refused.MessageText);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        await AssertLegacyTemplateAsync();

        async Task AssertLegacyTemplateAsync()
        {
            var oldRows = await db.Database.SqlQuery<int>($"""
                SELECT count(*)::integer AS "Value" FROM platform."PlatformWhatsAppTemplates" WHERE "Id" = {id} AND "HeaderFormat" IS NULL
                """).SingleAsync(ct);
            Assert.Equal(1, oldRows);
            const string table = """tenant."WhatsAppTemplates" """;
            Assert.True(await db.Database.SqlQuery<bool>($"""
                SELECT relforcerowsecurity AS "Value" FROM pg_catalog.pg_class WHERE oid = CAST({table} AS regclass)
                """).SingleAsync(ct));
        }
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
