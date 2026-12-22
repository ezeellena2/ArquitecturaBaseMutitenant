using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormCatalogsMigrationTests
{
    private const string DeleteCatalog = """DELETE FROM tenant."FormCatalogs" WHERE "TenantId" = @tenant AND "Id" = @id""";
    private const string LegacyDraft = """
        UPDATE tenant."FormDefinitions" SET "Draft" = jsonb_build_object('questions',
            jsonb_build_array(jsonb_build_object('catalogId', @id::uuid))) WHERE "TenantId" = @tenant AND "Prefix" = 'ORI'
        """;
    private const string LegacySuggestion = """
        INSERT INTO tenant."FormSuggestionSets" ("Id", "TenantId", "DefinitionId", "Revision", "Suggestions",
            "EditorSnapshot", "CreatedAtUtc", "CreatedByUserId")
        SELECT gen_random_uuid(), @tenant, "Id", 1, jsonb_build_array(jsonb_build_object('conditions', jsonb_build_array(
            jsonb_build_object('fieldId', gen_random_uuid(), 'operator', 'in', 'values', jsonb_build_array(@option::uuid))))),
            '{}', now(), gen_random_uuid() FROM tenant."FormDefinitions" WHERE "TenantId" = @tenant AND "Prefix" = 'ORI'
        """;

    [Fact]
    public async Task Catalog_capture_starts_at_insert_never_at_backfill_or_first_edit()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (client, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Alta");
        using var owner = client;
        var (peer, other, _) = await FormsTestData.BusinessAsync(isolated, "Otra");
        using var otherOwner = peer;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeHistory, ct);
        var id = Guid.CreateVersion7();
        const string insert = """
            INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
            VALUES (@tenant, @id, 'Anterior', 'Manual', 'Text', true, now()) RETURNING 1;
            """;
        await InTenantAsync(isolated, tenant, insert, id, ct);
        await migrator.MigrateAsync(cancellationToken: ct);
        await InTenantAsync(isolated, tenant, """UPDATE tenant."FormCatalogs" SET "Name" = 'Editado' WHERE "Id" = @id RETURNING 1""", id, ct);
        var blocked = await Assert.ThrowsAsync<PostgresException>(() => InTenantAsync(isolated, tenant, DeleteCatalog, id, ct));
        Assert.Equal(PostgresErrorCodes.CheckViolation, blocked.SqlState);
        const string births = """SELECT count(*) FROM tenant."FormCatalogHistoryKeys" WHERE NOT "IsOption" AND "ReferenceId" = @id""";
        await InTenantAsync(isolated, other, "BEGIN; " + insert + " ROLLBACK;", id, ct);
        Assert.Equal(0L, await InTenantAsync(isolated, other, births, id, ct));
        await InTenantAsync(isolated, other, insert, id, ct);
        Assert.Equal(1L, await InTenantAsync(isolated, other, births, id, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, tenant, births, id, ct));
        Assert.True(await RlsForcedAsync(isolated, "FormCatalogHistoryKeys", ct));
        await using var runtime = new NpgsqlConnection(isolated.RuntimeConnectionString);
        await runtime.OpenAsync(ct);
        await using var legacy = new NpgsqlCommand("""
            SELECT set_config('app.tenant_id', @org, false);
            UPDATE tenant."FormCatalogs" SET "Name" = 'Edición anterior' WHERE "Id" = @id;
            """, runtime);
        legacy.Parameters.AddWithValue("org", other.ToString());
        legacy.Parameters.AddWithValue("id", id);
        Assert.Equal(1, await legacy.ExecuteNonQueryAsync(ct));
        await using var forge = new NpgsqlCommand("""
            INSERT INTO tenant."FormCatalogHistoryKeys" ("TenantId", "IsOption", "ReferenceId", "CatalogId")
            VALUES (@tenant, false, @id, @id)
            """, runtime);
        forge.Parameters.AddWithValue("tenant", other);
        forge.Parameters.AddWithValue("id", Guid.CreateVersion7());
        var denied = await Assert.ThrowsAsync<PostgresException>(() => forge.ExecuteNonQueryAsync(ct));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, denied.SqlState);
        using var preview = await otherOwner.GetAsync($"{FormsTestData.Catalogs}/{id}/deletion", ct);
        preview.EnsureSuccessStatusCode();
        using var body = System.Text.Json.JsonDocument.Parse(await preview.Content.ReadAsStringAsync(ct));
        Assert.False(body.RootElement.GetProperty("canDelete").GetBoolean());
        Assert.Equal("HistoryIncomplete", body.RootElement.GetProperty("reason").GetString());
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(BeforeHistory, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Equal(1L, await InTenantAsync(isolated, other, births, id, ct));
    }

    [Fact]
    public async Task Backfill_measures_ten_thousand_drafts_and_suggestions_without_certifying_legacy_catalogs()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (browser, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Reconstrucción");
        using var owner = browser;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeHistory, ct);
        // Los contadores de opciones acumulan cambios por catálogo hasta el commit. Preparar la muestra
        // en transacciones cortas fuera del cronómetro, sin deshabilitar los triggers de la versión anterior.
        const string seed = """
            WITH catalogs AS (
                INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
                SELECT @tenant, gen_random_uuid(), 'C' || (n + @offset), 'Manual', 'Text', true, now()
                FROM generate_series(1, 100) n RETURNING "Id", "Name"
            ), items AS (
                INSERT INTO tenant."FormCatalogItems" ("TenantId", "Id", "CatalogId", "Position", "Code", "CodeNormalized", "Text", "IsActive", "ValueType", "CreatedAtUtc")
                SELECT @tenant, gen_random_uuid(), "Id", 0, "Name", "Name", "Name", true, 'Text', now()
                FROM catalogs RETURNING "Id", "Code"
            ), drafts AS (
                INSERT INTO tenant."FormDefinitions" ("TenantId", "Id", "Name", "Prefix", "CreatedAtUtc", "Audience", "Draft")
                SELECT @tenant, gen_random_uuid(), "Name", "Name", now(), 'Both',
                    jsonb_build_object('questions', jsonb_build_array(jsonb_build_object('catalogId',
                    CASE WHEN substring("Name" from 2)::int % 2 = 0 THEN "Id" END)))
                FROM catalogs RETURNING "Id", "Prefix"
            )
            INSERT INTO tenant."FormSuggestionSets" ("Id", "TenantId", "DefinitionId", "Revision", "Suggestions",
                "EditorSnapshot", "CreatedAtUtc", "CreatedByUserId")
            SELECT gen_random_uuid(), @tenant, f."Id", 1, '[]', jsonb_build_object('source', jsonb_build_object(
                'selectedOptions', jsonb_build_array(jsonb_build_object('id', i."Id")))), now(), gen_random_uuid()
            FROM drafts f JOIN items i ON i."Code" = f."Prefix";
            """;
        await using (var connection = new NpgsqlConnection(isolated.RuntimeConnectionString))
        {
            await connection.OpenAsync(ct);
            await using var batch = new NpgsqlCommand("SELECT set_config('app.tenant_id', @org, false); " + seed, connection);
            batch.Parameters.AddWithValue("org", tenant.ToString());
            batch.Parameters.AddWithValue("tenant", tenant);
            var offset = batch.Parameters.AddWithValue("offset", 0);
            for (var start = 0; start < 10000; start += 100)
            {
                offset.Value = start;
                Assert.Equal(100, await batch.ExecuteNonQueryAsync(ct));
            }
        }
        var migrations = db.Database.GetMigrations().ToArray();
        var backfill = Array.FindIndex(migrations, name => name.EndsWith("_FormCatalogUseBackfill", StringComparison.Ordinal));
        await migrator.MigrateAsync(migrations[backfill - 1], ct);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        await migrator.MigrateAsync(migrations[backfill], ct);
        timer.Stop();
        TestContext.Current.TestOutputHelper!.WriteLine($"FormCatalogUseBackfill (ms) = {timer.ElapsedMilliseconds}");
        Assert.Equal(10000L, await InTenantAsync(isolated, tenant, """
            SELECT count(*) FROM tenant."FormCatalogs" c JOIN tenant."FormCatalogUses" u
            ON (c."TenantId", c."Id") = (u."TenantId", u."CatalogId") WHERE c."TenantId" = @tenant
            """, tenant, ct));
        await migrator.MigrateAsync(cancellationToken: ct);
        Assert.Equal(0L, await InTenantAsync(isolated, tenant, """SELECT count(*) FROM tenant."FormCatalogHistoryKeys" """, tenant, ct));
    }

    private static readonly string[] LegacyOrigins = ["draft", "suggestion", "version", "rule", "source", "person", "value", "row", "import"];

    public static TheoryData<string, bool> LegacyWriters
    {
        get
        {
            var cases = new TheoryData<string, bool>();
            foreach (var origin in LegacyOrigins)
            {
                cases.Add(origin, false);
                cases.Add(origin, true);
            }
            return cases;
        }
    }

    [Theory]
    [MemberData(nameof(LegacyWriters))]
    public async Task Catalog_capture_serializes_a_legacy_writer_and_a_physical_delete(string origin, bool deleteFirst)
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (client, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Carrera");
        using var owner = client;
        var id = await CatalogWithAnOptionAsync(isolated, tenant, false, ct);
        await InTenantAsync(isolated, tenant, """
            INSERT INTO tenant."FormDefinitions" ("TenantId", "Id", "CreatedAtUtc", "Name", "Prefix", "Audience", "Draft")
            VALUES (@tenant, gen_random_uuid(), now(), 'Origen', 'ORI', 'Both', '{"questions":[]}') RETURNING 1;
            """, id, ct);

        if (origin is "value" or "row")
            await InTenantAsync(isolated, tenant, LegacyAnswer, id, ct);
        Assert.Equal(0L, await InTenantAsync(isolated, tenant, HistoryCount, id, ct));
        await using var first = new NpgsqlConnection(isolated.RuntimeConnectionString);
        await using var second = new NpgsqlConnection(isolated.RuntimeConnectionString);
        foreach (var connection in new[] { first, second })
        {
            await connection.OpenAsync(ct);
            await using var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection);
            enter.Parameters.AddWithValue("tenant", tenant.ToString());
            await enter.ExecuteNonQueryAsync(ct);
        }

        await using var lookup = new NpgsqlCommand("""SELECT "Id" FROM tenant."FormCatalogItems" WHERE "CatalogId" = @id""", first);
        lookup.Parameters.AddWithValue("id", id);
        var option = Assert.IsType<Guid>(await lookup.ExecuteScalarAsync(ct));
        var write = LegacyWrite(origin);
        await using var holder = new NpgsqlCommand(deleteFirst ? DeleteCatalog : write, first);
        await using var contender = new NpgsqlCommand(deleteFirst ? write : DeleteCatalog, second);
        foreach (var command in new[] { holder, contender })
        {
            command.Parameters.AddWithValue("tenant", tenant);
            command.Parameters.AddWithValue("id", id);
            command.Parameters.AddWithValue("option", option);
        }

        await using var transaction = await first.BeginTransactionAsync(ct);
        Assert.Equal(1, await holder.ExecuteNonQueryAsync(ct));
        var waiting = contender.ExecuteNonQueryAsync(ct);
        await using var blocked = new NpgsqlCommand("SELECT pg_backend_pid() = ANY(pg_blocking_pids(@pid))", first);
        blocked.Parameters.AddWithValue("pid", second.ProcessID);
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (!waiting.IsCompleted && elapsed.Elapsed < TimeSpan.FromSeconds(10)
            && !Equals(true, await blocked.ExecuteScalarAsync(ct)))
            await Task.Delay(25, ct);
        var observed = Equals(true, await blocked.ExecuteScalarAsync(ct));
        await transaction.CommitAsync(ct);
        var failure = await Assert.ThrowsAsync<PostgresException>(() => waiting);
        Assert.True(observed);
        Assert.Equal(deleteFirst ? PostgresErrorCodes.ForeignKeyViolation : PostgresErrorCodes.CheckViolation, failure.SqlState);
        if (deleteFirst)
        {
            // Una copia vieja puede reintentar con el id de una opción que ya desapareció en cascada.
            var retry = await Assert.ThrowsAsync<PostgresException>(() => contender.ExecuteNonQueryAsync(ct));
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, retry.SqlState);
        }
        Assert.Equal(deleteFirst ? 0L : 1L, await InTenantAsync(isolated, tenant, HistoryCount, id, ct));
        Assert.Equal(deleteFirst ? 0L : 1L, await InTenantAsync(isolated, tenant,
            """SELECT count(*) FROM tenant."FormCatalogItems" WHERE "CatalogId" = @id""", id, ct));
    }

    // La respuesta sin valores usa la versión 2. La versión 1 queda para el escritor independiente de versiones.
    private const string LegacyAnswer = """
        WITH version AS (
            INSERT INTO tenant."FormVersions" ("Id", "TenantId", "DefinitionId", "Number", "Name", "Audience", "Questions",
                "SubmitLabel", "ContentHash", "CreatedAtUtc", "CreatedByUserId")
            SELECT gen_random_uuid(), @tenant, "Id", 2, 'Anterior', 'Both', '[]', 'Enviar', 'hash', now(), gen_random_uuid()
            FROM tenant."FormDefinitions" WHERE "TenantId" = @tenant AND "Prefix" = 'ORI' RETURNING "DefinitionId", "Id"
        )
        INSERT INTO tenant."FormRecords" ("TenantId", "Id", "DefinitionId", "VersionId", "Number", "SourceKey", "Channel",
            "RespondentKind", "RespondentCompanyIds", "SubmittedAtUtc", "CreatedAtUtc")
        SELECT @tenant, gen_random_uuid(), "DefinitionId", "Id", 1, 'web:test', 'web', 'Member', ARRAY[]::uuid[], now(), now()
        FROM version RETURNING 1
        """;

    private static string LegacyWrite(string origin) => origin switch
    {
        "draft" => LegacyDraft,
        "suggestion" => LegacySuggestion,
        "version" => """
            INSERT INTO tenant."FormVersions" ("Id", "TenantId", "DefinitionId", "Number", "Name", "Audience", "Questions",
                "SubmitLabel", "ContentHash", "CreatedAtUtc", "CreatedByUserId")
            SELECT gen_random_uuid(), @tenant, "Id", 1, 'Anterior', 'Both', jsonb_build_array(jsonb_build_object('catalogId', @id::uuid)),
                'Enviar', 'hash', now(), gen_random_uuid() FROM tenant."FormDefinitions" WHERE "TenantId" = @tenant AND "Prefix" = 'ORI'
            """,
        "rule" => """
            INSERT INTO tenant."FormRuleSets" ("Id", "TenantId", "DefinitionId", "Revision", "Rules", "Questions", "CreatedAtUtc", "CreatedByUserId")
            SELECT gen_random_uuid(), @tenant, "Id", 1, jsonb_build_array(jsonb_build_object('selectedOptions',
                jsonb_build_array(jsonb_build_object('id', @option::uuid)))), '[]', now(), gen_random_uuid()
            FROM tenant."FormDefinitions" WHERE "TenantId" = @tenant AND "Prefix" = 'ORI'
            """,
        "source" => """
            INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc", "FieldsJson")
            VALUES (@tenant, gen_random_uuid(), 'Dependiente', 'Manual', 'Text', true, now(),
                jsonb_build_array(jsonb_build_object('sourceCatalogId', @id::uuid, 'isActive', false)))
            """,
        "person" => """
            INSERT INTO tenant."FormPersonDataDefinitions" ("Id", "TenantId", "CreatedAtUtc", "Name", "NameNormalized",
                "Key", "Type", "CatalogId", "Position", "IsActive")
            VALUES (gen_random_uuid(), @tenant, now(), 'Zona', 'ZONA', 'zona', 'Catalog', @id, 0, false)
            """,
        "value" => """
            INSERT INTO tenant."FormRecordValues" ("TenantId", "RecordId", "FieldId", "Position", "Type", "CatalogId", "ChoiceId", "ChoiceLabel")
            SELECT @tenant, "Id", gen_random_uuid(), 0, 'Choice', @id, @option, 'Chico' FROM tenant."FormRecords"
            WHERE "TenantId" = @tenant AND "SourceKey" = 'web:test'
            """,
        "row" => """
            INSERT INTO tenant."FormRecordRowValues" ("TenantId", "RecordId", "BlockFieldId", "RowPosition", "FieldId", "Type",
                "CatalogId", "ChoiceId", "ChoiceLabel")
            SELECT @tenant, "Id", gen_random_uuid(), 0, gen_random_uuid(), 'Choice', @id, @option, 'Chico' FROM tenant."FormRecords"
            WHERE "TenantId" = @tenant AND "SourceKey" = 'web:test'
            """,
        "import" => """
            INSERT INTO tenant."FormAuthoringOutcomes" ("TenantId", "ProposalId", "CreatedId", "Kind", "TurnId", "Provenance")
            VALUES (@tenant, gen_random_uuid(), @id, 'CatalogImport', gen_random_uuid(), '{}')
            """,
        _ => throw new ArgumentOutOfRangeException(nameof(origin)),
    };
}
