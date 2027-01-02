using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormCatalogsMigrationTests
{
    private const string HistoryCount = """SELECT count(*) FROM tenant."FormCatalogUses" WHERE "CatalogId" = @id""";
    private const string BeforeHistory = "20261217213417_FormActionRecoveryPages";

    [Fact]
    public async Task Backfill_crosses_a_batch_boundary_without_certifying_a_previously_erased_use_in_another_organization()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (browser, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Lote");
        using var owner = browser;
        var (otherBrowser, other, _) = await FormsTestData.BusinessAsync(isolated, "Sin evidencia");
        using var otherOwner = otherBrowser;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeHistory, ct);

        var id = Guid.CreateVersion7();
        const string seed = """
            WITH catalogs AS (
                INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
                SELECT @tenant, CASE WHEN n = 1 THEN @id ELSE gen_random_uuid() END, 'Lote ' || n, 'Manual', 'Text', true, now()
                FROM generate_series(1, 257) n RETURNING "Id", "Name"
            ), drafts AS (
                INSERT INTO tenant."FormDefinitions" ("TenantId", "Id", "Name", "Prefix", "CreatedAtUtc", "Audience", "Draft")
                SELECT @tenant, gen_random_uuid(), "Name", 'L' || split_part("Name", ' ', 2), now(), 'Both',
                    jsonb_build_object('questions', jsonb_build_array(jsonb_build_object('catalogId', "Id")))
                FROM catalogs RETURNING 1
            ) SELECT count(*) FROM drafts;
            """;
        Assert.Equal(257L, await InTenantAsync(isolated, tenant, seed, id, ct));
        Assert.Equal(257L, await InTenantAsync(isolated, other, seed, id, ct));
        await InTenantAsync(isolated, other, """
            UPDATE tenant."FormDefinitions" SET "Draft" = '{"questions":[]}' WHERE "Prefix" = 'L1' RETURNING 1;
            """, id, ct);
        await migrator.MigrateAsync(cancellationToken: ct);

        const string total = """SELECT count(*) FROM tenant."FormCatalogUses" """;
        Assert.Equal(257L, await InTenantAsync(isolated, tenant, total, id, ct));
        Assert.Equal(256L, await InTenantAsync(isolated, other, total, id, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, HistoryCount, id, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, other, HistoryCount, id, ct));
        using var response = await otherOwner.GetAsync($"{FormsTestData.Catalogs}/{id}/deletion", ct);
        response.EnsureSuccessStatusCode();
        using var body = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        Assert.False(body.RootElement.GetProperty("canDelete").GetBoolean());
        Assert.Equal("HistoryIncomplete", body.RootElement.GetProperty("reason").GetString());
    }

    [Fact]
    public async Task Usage_survives_deleted_drafts_retired_versions_and_changes_by_an_old_writer_but_not_rollback()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (browser, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Historial privado");
        using var owner = browser;
        var (otherBrowser, other, _) = await FormsTestData.BusinessAsync(isolated, "Historial ajeno");
        using var otherOwner = otherBrowser;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeHistory, ct);

        var channel = await AuditChannelOnOldSchema.AddAsync(isolated, ct);
        var draft = await FormsTestData.CreateManualAsync(isolated, tenant, "Antes");
        var version = await FormsTestData.CreateManualAsync(isolated, tenant, "Retirado");
        var live = await FormsTestData.CreateManualAsync(isolated, tenant, "Después");
        await InTenantAsync(isolated, tenant, """
            INSERT INTO tenant."FormDefinitions" ("Id", "TenantId", "CreatedAtUtc", "Name", "Prefix", "Audience", "Draft", "IsDeleted", "DeletedAtUtc")
            VALUES (gen_random_uuid(), @tenant, now(), 'Borrado', 'BOR', 'Both',
                jsonb_build_object('questions', jsonb_build_array(jsonb_build_object('catalogId', @id::uuid))), true, now()) RETURNING 1;
            """, draft.Id, ct);
        await InTenantAsync(isolated, tenant, """
            INSERT INTO tenant."FormVersions" ("Id", "TenantId", "DefinitionId", "Number", "Name", "Audience", "Questions",
                "SubmitLabel", "ContentHash", "CreatedAtUtc", "CreatedByUserId")
            SELECT gen_random_uuid(), @tenant, "Id", 1, 'Retirado', 'Both',
                jsonb_build_array(jsonb_build_object('catalogId', @id::uuid)), 'Enviar', 'hash', now(), gen_random_uuid()
            FROM tenant."FormDefinitions" WHERE "Prefix" = 'BOR' RETURNING 1;
            """, version.Id, ct);

        var rules = await FormsTestData.CreateManualAsync(isolated, tenant, "Reglas");
        var source = await FormsTestData.CreateManualAsync(isolated, tenant, "Fuente");
        var data = await FormsTestData.CreateManualAsync(isolated, tenant, "Dato");
        await channel.DisposeAsync();
        await InTenantAsync(isolated, tenant, """
            INSERT INTO tenant."FormRuleSets" ("Id", "TenantId", "DefinitionId", "Revision", "Rules", "Questions", "CreatedAtUtc", "CreatedByUserId")
            SELECT gen_random_uuid(), @tenant, "Id", 1, '[]', jsonb_build_array(jsonb_build_object('catalogId', @id::uuid)), now(), gen_random_uuid()
            FROM tenant."FormDefinitions" WHERE "Prefix" = 'BOR' RETURNING 1;
            """, rules.Id, ct);
        await InTenantAsync(isolated, tenant, """
            UPDATE tenant."FormCatalogs" SET "FieldsJson" = jsonb_build_array(
                jsonb_build_object('sourceCatalogId', @id::uuid, 'isActive', false)) WHERE "Name" = 'Antes' RETURNING 1;
            """, source.Id, ct);
        await InTenantAsync(isolated, tenant, """
            INSERT INTO tenant."FormPersonDataDefinitions" ("Id", "TenantId", "CreatedAtUtc", "Name", "NameNormalized",
                "Key", "Type", "CatalogId", "Position", "IsActive")
            VALUES (gen_random_uuid(), @tenant, now(), 'Zona', 'ZONA', 'zona', 'Catalog', @id, 0, false) RETURNING 1;
            """, data.Id, ct);

        // Una API anterior puede quitar el campo después de instalar la captura y antes de reconstruir.
        var capture = Assert.Single(db.Database.GetMigrations(), name => name.EndsWith("_FormCatalogUseHistory", StringComparison.Ordinal));
        await migrator.MigrateAsync(capture, ct);
        Assert.Equal(0L, await InTenantAsync(isolated, tenant, HistoryCount, source.Id, ct));
        await InTenantAsync(isolated, tenant, """
            UPDATE tenant."FormCatalogs" SET "FieldsJson" = '[]' WHERE "Id" = @id RETURNING 1;
            """, draft.Id, ct);
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, HistoryCount, source.Id, ct));

        await migrator.MigrateAsync(cancellationToken: ct);
        foreach (var catalog in new[] { rules, source, data })
            Assert.Equal(1L, await InTenantAsync(isolated, tenant, HistoryCount, catalog.Id, ct));
        Assert.True(await RlsForcedAsync(isolated, "FormCatalogUses", ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, HistoryCount, draft.Id, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, HistoryCount, version.Id, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, other, HistoryCount, draft.Id, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, tenant, HistoryCount, live.Id, ct));

        const string legacy = """
            UPDATE tenant."FormDefinitions" SET "Draft" = jsonb_build_object('questions',
                jsonb_build_array(jsonb_build_object('catalogId', @id::uuid), jsonb_build_object('catalogId', @id::uuid)))
            WHERE "Prefix" = 'BOR';
            UPDATE tenant."FormDefinitions" SET "Draft" = '{"questions":[]}' WHERE "Prefix" = 'BOR';
            """;
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, "BEGIN; " + legacy + HistoryCount + "; ROLLBACK;", live.Id, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, tenant, HistoryCount, live.Id, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, legacy + HistoryCount, live.Id, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, legacy + HistoryCount, live.Id, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, other, HistoryCount, live.Id, ct));
        using var unchanged = await owner.GetAsync($"{FormsTestData.Catalogs}/{live.Id}/deletion", ct);
        unchanged.EnsureSuccessStatusCode();
        using var body = System.Text.Json.JsonDocument.Parse(await unchanged.Content.ReadAsStringAsync(ct));
        Assert.Equal(live.Version, body.RootElement.GetProperty("version").GetUInt32());
        Assert.False(body.RootElement.GetProperty("canDelete").GetBoolean());
        Assert.Equal("Used", body.RootElement.GetProperty("reason").GetString());

        var immutable = await Assert.ThrowsAsync<PostgresException>(() => InTenantAsync(isolated, tenant,
            """DELETE FROM tenant."FormCatalogUses" WHERE "CatalogId" = @id RETURNING 1""", live.Id, ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, immutable.SqlState);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(BeforeHistory, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.True(await RlsForcedAsync(isolated, "FormCatalogUses", ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, HistoryCount, live.Id, ct));
    }
}
