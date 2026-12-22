using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppLinkRetentionMigrationTests
{
    [Fact]
    public async Task Cutoff_function_can_be_applied_reverted_and_applied_again()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory { ManualDispatch = true };
        await factory.InitializeAsync();
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = db.Database.GetMigrations().ToArray();
        var index = Array.FindIndex(migrations, name => name.EndsWith("_WhatsAppLinkRetention", StringComparison.Ordinal));
        Assert.True(index > 0);
        var previous = migrations[index - 1];
        var current = migrations[index];
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(previous, ct);

        Assert.False(await InstalledAsync());
        await migrator.MigrateAsync(current, ct);
        Assert.True(await InstalledAsync());
        await migrator.MigrateAsync(previous, ct);
        Assert.False(await InstalledAsync());
        await migrator.MigrateAsync(current, ct);
        Assert.True(await InstalledAsync());

        Task<bool> InstalledAsync() => db.Database.SqlQuery<bool>($"""
            SELECT pg_catalog.to_regprocedure('engagement.whatsapp_link_cutoffs(uuid[],timestamp with time zone)') IS NOT NULL AS "Value"
            """).SingleAsync(ct);
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
