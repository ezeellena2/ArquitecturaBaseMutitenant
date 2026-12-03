using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// Revisa que las migraciones productivas no incluyan las tablas exclusivas de tests. Que el modelo no tenga cambios
/// sin migración lo comprueba <see cref="ModelSnapshotTests"/>.
/// </summary>
public sealed class MigrationsTests
{
    [Fact]
    public void Initial_migration_creates_e2_schema_without_business_test_tables_or_identity_users()
    {
        using var context = CreateContext();
        var initialMigration = context.Database.GetMigrations().First();
        var script = context.GetService<IMigrator>().GenerateScript(toMigration: initialMigration);

        foreach (var schema in new[] { "platform", "identity", "tenant", "public_site", "engagement" })
        {
            Assert.Contains($"CREATE SCHEMA {schema};", script, StringComparison.Ordinal);
        }

        foreach (var table in new[]
        {
            "Currencies", "CurrencyTranslations", "Countries", "CountryTranslations", "TimeZones",
            "TimeZoneCountries", "TimeZoneTranslations", "Cultures", "CultureTranslations", "TaxIdTypes",
            "TaxIdTypeTranslations"
        })
        {
            Assert.Contains($"CREATE TABLE platform.\"{table}\"", script, StringComparison.Ordinal);
        }

        Assert.Contains("CREATE TABLE platform.\"IdempotencyKeys\"", script, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE tenant.\"AuditEntries\"", script, StringComparison.Ordinal);
        Assert.Contains("unaccent", script, StringComparison.Ordinal);
        Assert.Contains("pg_trgm", script, StringComparison.Ordinal);
        Assert.Contains("f_unaccent", script, StringComparison.Ordinal);
        Assert.Contains("prevent_tenant_change", script, StringComparison.Ordinal);
        Assert.Contains("prevent_update_delete", script, StringComparison.Ordinal);
        Assert.Contains("FORCE ROW LEVEL SECURITY", script, StringComparison.Ordinal);
        Assert.Contains("mt_app", script, StringComparison.Ordinal);
        Assert.DoesNotContain("AspNetUsers", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Widgets", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Posters", script, StringComparison.Ordinal);
        Assert.DoesNotContain("Deals", script, StringComparison.Ordinal);
    }

    [Fact]
    public void Culture_day_periods_have_a_forward_migration()
    {
        using var context = CreateContext();
        var script = context.GetService<IMigrator>().GenerateScript();

        Assert.Contains("ALTER TABLE platform.\"Cultures\" ADD \"AmDesignator\" text NOT NULL", script,
            StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE platform.\"Cultures\" ADD \"PmDesignator\" text NOT NULL", script,
            StringComparison.Ordinal);
    }

    [Fact]
    public void Member_audit_backfill_runs_before_forced_rls_is_restored()
    {
        using var context = CreateContext();
        var script = context.GetService<IMigrator>().GenerateScript(
            fromMigration: "20261002011150_RoleAccessProjection",
            toMigration: "20261002212624_MemberAuditAndConcurrency");

        var disableRls = script.IndexOf("ALTER TABLE tenant.\"Members\" DISABLE ROW LEVEL SECURITY;",
            StringComparison.Ordinal);
        var backfill = script.IndexOf("UPDATE tenant.\"Members\" SET \"CreatedAtUtc\" = COALESCE(\"JoinedAtUtc\", CURRENT_TIMESTAMP);",
            StringComparison.Ordinal);
        var enableRls = script.IndexOf("ALTER TABLE tenant.\"Members\" ENABLE ROW LEVEL SECURITY;",
            StringComparison.Ordinal);
        var forceRls = script.IndexOf("ALTER TABLE tenant.\"Members\" FORCE ROW LEVEL SECURITY;",
            StringComparison.Ordinal);
        var requireCreatedAt = script.IndexOf("ALTER COLUMN \"CreatedAtUtc\" SET NOT NULL",
            StringComparison.Ordinal);

        Assert.True(disableRls >= 0 && disableRls < backfill);
        Assert.True(backfill < enableRls && enableRls < forceRls);
        Assert.True(forceRls < requireCreatedAt);
    }

    [Fact]
    public void WhatsApp_template_state_ownership_migration_sets_lock_timeout_and_guards_down_data_loss()
    {
        using var context = CreateContext();
        var migrations = context.Database.GetMigrations().ToArray();
        var target = Assert.Single(migrations, name => name.EndsWith("_WhatsAppTemplateStateOwnership", StringComparison.Ordinal));
        var previous = migrations[Array.IndexOf(migrations, target) - 1];
        var migrator = context.GetService<IMigrator>();

        var up = migrator.GenerateScript(fromMigration: previous, toMigration: target);
        Assert.Contains("SET LOCAL lock_timeout = '5s';", up, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE identity.\"WhatsAppTemplateStates\" ADD \"IsUnowned\" boolean NOT NULL DEFAULT FALSE;", up, StringComparison.Ordinal);
        Assert.Contains("ALTER TABLE identity.\"WhatsAppTemplateStates\" ADD \"PendingDeletion\" boolean NOT NULL DEFAULT FALSE;", up, StringComparison.Ordinal);

        var down = migrator.GenerateScript(fromMigration: target, toMigration: previous);
        Assert.Contains("SET LOCAL lock_timeout = '5s';", down, StringComparison.Ordinal);
        Assert.Contains("WHERE \"IsUnowned\" OR \"PendingDeletion\"", down, StringComparison.Ordinal);
        Assert.Contains("RAISE EXCEPTION", down, StringComparison.Ordinal);
    }

    private static ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql("Host=localhost;Database=migration_model_test");
        options.UseOpenIddict<Guid>();
        return new ApplicationDbContext(options.Options, new TestTenantContext());
    }

    private sealed class TestTenantContext : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
