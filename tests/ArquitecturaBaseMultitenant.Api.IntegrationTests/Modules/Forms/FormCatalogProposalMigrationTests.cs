using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class FormCatalogProposalMigrationTests
{
    [Fact]
    public async Task Existing_catalogs_survive_a_round_trip_and_proposal_attribution_blocks_rollback()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var (browser, organization, _) = await FormsTestData.BusinessAsync(factory, "Migración de propuestas");
        using var owner = browser;
        var catalog = await FormsTestData.CreateManualAsync(factory, organization, "Catálogo previo");

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(factory.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = db.Database.GetMigrations().ToArray();
        var current = Assert.Single(migrations, id => id.EndsWith("_FormCatalogProposals", StringComparison.Ordinal));
        var before = migrations[Array.IndexOf(migrations, current) - 1];
        var migrator = db.GetService<IMigrator>();

        // La cuenta de prueba dejó avisos de correo modernos. Esta base es exclusiva del caso.
        await MessagingEnvelopes.ClearAsync(factory.AdminConnectionString, ct);
        await migrator.MigrateAsync(before, ct);
        Assert.DoesNotContain(current, await db.Database.GetAppliedMigrationsAsync(ct));
        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        var path = $"{FormsTestData.Catalogs}/{catalog.Id:D}";
        using (var response = await owner.GetAsync(path, ct))
        {
            response.EnsureSuccessStatusCode();
            using var detail = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            Assert.True(detail.RootElement.GetProperty("isActive").GetBoolean());
            Assert.False(detail.RootElement.TryGetProperty("proposal", out _));
        }

        await using (var transaction = await db.Database.BeginTransactionAsync(ct))
        {
            await db.Database.ExecuteSqlAsync($"SELECT set_config('app.tenant_id', {organization.ToString("D")}, true)", ct);
            var changed = await db.Database.ExecuteSqlAsync($$"""
                UPDATE tenant."FormCatalogs" SET "IsActive" = false, "ProposalState" = 'Pending',
                    "Proposal" = '{"channel":"home","requestedAtUtc":"2026-12-12T10:30:00Z"}'::jsonb
                WHERE "TenantId" = {{organization}} AND "Id" = {{catalog.Id}}
                """, ct);
            Assert.Equal(1, changed);
            await transaction.CommitAsync(ct);
        }

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(current, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await db.Database.SqlQuery<bool>($"""
            SELECT relforcerowsecurity AS "Value" FROM pg_class WHERE oid = 'tenant."FormCatalogs"'::regclass
            """).SingleAsync(ct));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("A migration does not have an organization.");
    }
}
