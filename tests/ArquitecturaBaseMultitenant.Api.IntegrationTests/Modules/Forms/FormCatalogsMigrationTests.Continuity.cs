using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormCatalogsMigrationTests
{
    private const string Continuous = """
        SELECT count(*) FROM tenant."FormCatalogHistoryKeys"
        WHERE NOT "IsOption" AND "ReferenceId" = @id AND "CatalogId" = @id
            AND "CaptureRevision" = tenant.catalog_capture_revision()
        """;

    [Fact]
    public async Task Continuity_starts_with_a_protected_birth_never_with_an_edit_or_reenabled_writer()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (client, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Continuidad");
        using var owner = client;
        var (otherClient, other, _) = await FormsTestData.BusinessAsync(isolated, "Otra organización");
        using var peer = otherClient;
        var catalog = await FormsTestData.CreateManualAsync(isolated, tenant, "Con cobertura", ("S", "Chico"));
        Assert.Equal(1L, await RuntimeAsync(isolated, tenant, Continuous, catalog.Id, false, ct));
        Assert.Equal(0L, await RuntimeAsync(isolated, other, Continuous, catalog.Id, false, ct));

        // Una API anterior puede guardar y sobrescribir el único uso si se interrumpe un escritor.
        await using var admin = new NpgsqlConnection(isolated.AdminConnectionString);
        await admin.OpenAsync(ct);
        await using var disable = new NpgsqlCommand("""ALTER TABLE tenant."FormDefinitions" DISABLE TRIGGER remember_catalog_use""", admin);
        await disable.ExecuteNonQueryAsync(ct);
        Assert.Equal(0L, await RuntimeAsync(isolated, tenant, Continuous, catalog.Id, false, ct));
        var gap = Guid.CreateVersion7();
        Assert.Equal(1L, await RuntimeAsync(isolated, tenant, RestoreCreate, gap, false, ct));
        await InTenantAsync(isolated, tenant, """
            INSERT INTO tenant."FormDefinitions" ("TenantId", "Id", "CreatedAtUtc", "Name", "Prefix", "Audience", "Draft")
            VALUES (@tenant, gen_random_uuid(), now(), 'Oculto', 'ORI', 'Both',
                jsonb_build_object('questions', jsonb_build_array(jsonb_build_object('catalogId', @id::uuid))));
            UPDATE tenant."FormDefinitions" SET "Draft" = '{"questions":[]}' WHERE "Prefix" = 'ORI' RETURNING 1;
            """, catalog.Id, ct);
        await using var enable = new NpgsqlCommand("""ALTER TABLE tenant."FormDefinitions" ENABLE TRIGGER remember_catalog_use""", admin);
        await enable.ExecuteNonQueryAsync(ct);
        Assert.Equal(0L, await RuntimeAsync(isolated, tenant, HistoryCount, catalog.Id, false, ct));
        Assert.Equal(0L, await RuntimeAsync(isolated, tenant, Continuous, catalog.Id, false, ct));
        Assert.Equal(0L, await RuntimeAsync(isolated, tenant, Continuous, gap, false, ct));
        var rejected = await Assert.ThrowsAsync<PostgresException>(() => RuntimeAsync(isolated, tenant, DeleteCatalog, catalog.Id, false, ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, rejected.SqlState);
        await InTenantAsync(isolated, tenant, """UPDATE tenant."FormCatalogs" SET "Name" = 'Editado' WHERE "Id" = @id RETURNING 1""", gap, ct);
        Assert.Equal(0L, await RuntimeAsync(isolated, tenant, Continuous, gap, false, ct));
    }

    [Fact]
    public async Task Continuity_requires_every_writer_and_detects_even_a_reenabled_trigger()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        await using var admin = new NpgsqlConnection(isolated.AdminConnectionString);
        await admin.OpenAsync(ct);
        string[] sources = ["FormDefinitions", "FormVersions", "FormRuleSets", "FormSuggestionSets",
            "FormCatalogs", "FormAuthoringOutcomes", "FormRecordValues", "FormRecordRowValues", "FormPersonDataDefinitions"];
        foreach (var table in sources)
        {
            string[] triggers = table is "FormRecordValues" or "FormRecordRowValues" or "FormPersonDataDefinitions"
                ? ["remember_catalog_insert", "remember_catalog_update", "remember_catalog_delete"]
                : ["remember_catalog_use"];
            foreach (var trigger in triggers)
            {
                await using var transaction = await admin.BeginTransactionAsync(ct);
                await using var check = new NpgsqlCommand("SELECT tenant.catalog_capture_revision() IS NOT NULL", admin, transaction);
                Assert.Equal(true, await check.ExecuteScalarAsync(ct));
                foreach (var action in new[] { "DISABLE", "ENABLE" })
                {
                    await using var alter = new NpgsqlCommand($"""ALTER TABLE tenant."{table}" {action} TRIGGER {trigger}""", admin, transaction);
                    await alter.ExecuteNonQueryAsync(ct);
                    Assert.True(await check.ExecuteScalarAsync(ct) is false, $"{table} {action} {trigger}");
                }
                await transaction.RollbackAsync(ct);
            }
        }
    }

    [Fact]
    public async Task Continuity_migration_does_not_certify_previous_births_and_refuses_loss_of_new_evidence()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (client, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Dos versiones");
        using var owner = client;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        var previous = db.Database.GetMigrations().TakeWhile(m => !m.EndsWith("_FormCatalogContinuity", StringComparison.Ordinal)).Last();
        await migrator.MigrateAsync(previous, ct);
        Assert.Equal(previous, (await db.Database.GetAppliedMigrationsAsync(ct)).Last());
        var old = Guid.CreateVersion7();
        Assert.Equal(1L, await RuntimeAsync(isolated, tenant, RestoreCreate, old, false, ct));
        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal(1L, await RuntimeAsync(isolated, tenant, RestoreBirths, old, false, ct));
        var forged = await Assert.ThrowsAsync<PostgresException>(() => RuntimeAsync(isolated, tenant, """
            UPDATE tenant."FormCatalogHistoryKeys" SET "CaptureRevision" = tenant.catalog_capture_revision()
            WHERE "TenantId" = @tenant AND "ReferenceId" = @id RETURNING 1
            """, old, false, ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, forged.SqlState);
        Assert.Equal(0L, await RuntimeAsync(isolated, tenant, Continuous, old, false, ct));
        var rejected = await Assert.ThrowsAsync<PostgresException>(() => RuntimeAsync(isolated, tenant, DeleteCatalog, old, false, ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, rejected.SqlState);
        var fresh = await FormsTestData.CreateManualAsync(isolated, tenant, "Posterior");
        Assert.Equal(1L, await RuntimeAsync(isolated, tenant, Continuous, fresh.Id, false, ct));
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(previous, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal(1L, await RuntimeAsync(isolated, tenant, Continuous, fresh.Id, false, ct));
    }
}
