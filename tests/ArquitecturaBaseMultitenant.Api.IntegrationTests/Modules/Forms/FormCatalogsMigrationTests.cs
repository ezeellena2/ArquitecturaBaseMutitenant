using UniqueKeys = ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence.UniqueKeys;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>
/// La migración de los catálogos de ida y vuelta (guía de migración, paso 4): con un catálogo guardado el Down se niega antes de
/// cualquier DDL y con la RLS forzada; sin catálogos vuelve atrás, aunque haya una barrera de archivos, que vence sola, y vuelve a
/// subir con sus restricciones diferidas, su RLS y sus índices. La guarda corre como la migración: el dueño, sin organización.
/// </summary>
public sealed partial class FormCatalogsMigrationTests
{
    private const string Before = "20261127120737_SystemRoleFormCatalogPermissions";
    private const string Catalogs = "20261127123346_FormCatalogs";
    private const string BeforeFields = "20261128073616_WhatsAppMessageFailureReason";
    private const string Fields = "20261128085938_FormCatalogFields";
    private const string BeforeReferences = "20261209131212_DeadLetterHealthIndex";

    [Fact]
    public async Task Formula_references_are_backfilled_from_the_sealed_version_and_guard_a_rollback()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = isolated.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(isolated, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Fórmulas " + Guid.NewGuid().ToString("N")[..8], ct);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrations = db.Database.GetMigrations().ToArray();
        var first = Assert.Single(migrations, id => id.EndsWith("_FormLogic", StringComparison.Ordinal));
        var before = migrations[Array.IndexOf(migrations, first) - 1];
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(before, ct);
        Assert.DoesNotContain(first, await db.Database.GetAppliedMigrationsAsync(ct));

        var catalogId = Guid.NewGuid();
        await InTenantAsync(isolated, tenantId, """
            WITH definition AS (
                INSERT INTO tenant."FormDefinitions" ("Id", "TenantId", "CreatedAtUtc", "Name", "Prefix", "Audience", "Draft")
                VALUES (gen_random_uuid(), @tenant, now(), 'Pedido', 'PED', 'Both',
                    jsonb_build_object('questions', jsonb_build_array(jsonb_build_object('catalogId', @id::uuid, 'fieldId', @id::uuid,
                        'label', 'Producto', 'presentation', jsonb_build_object('title', jsonb_build_array('field:' || @id::uuid::text))))))
                RETURNING "Id"
            ), version AS (
                INSERT INTO tenant."FormVersions" ("Id", "TenantId", "DefinitionId", "Number", "Name", "Audience", "Questions",
                    "SubmitLabel", "ContentHash", "CreatedAtUtc", "CreatedByUserId")
                SELECT gen_random_uuid(), @tenant, "Id", 1, 'Pedido', 'Both',
                    jsonb_build_array(jsonb_build_object('type', 'Choice', 'catalogId', @id::uuid, 'fieldId', @id::uuid),
                        jsonb_build_object('type', 'Calculation', 'fieldId', gen_random_uuid(), 'label', 'Total sellado',
                            'calculation', jsonb_build_object('tokens', jsonb_build_array(
                                jsonb_build_object('kind', 'CatalogField', 'fieldId', @id::uuid, 'catalogFieldId', @id::uuid))))),
                    'Enviar', 'hash', now(), gen_random_uuid() FROM definition RETURNING "Id", "DefinitionId"
            )
            INSERT INTO tenant."FormDefinitionStates" ("TenantId", "DefinitionId", "ActiveVersionId", "LastRecordNumber")
            SELECT @tenant, "DefinitionId", "Id", 0 FROM version RETURNING 1;
            """, catalogId, ct);

        await migrator.MigrateAsync(cancellationToken: ct);
        const string calculate = """
            SELECT count(*) FROM tenant."FormCatalogFieldReferences"
            WHERE "CatalogId" = @id AND "CatalogFieldId" = @id AND "ByCalculation"
                AND NOT "ByFilter" AND "IsActiveVersion" AND "QuestionLabel" = 'Total sellado'
            """;
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, calculate, catalogId, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, Guid.NewGuid(), calculate, catalogId, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """
            SELECT count(*) FROM tenant."FormCatalogFieldReferences"
            WHERE "CatalogId" = @id AND NOT "ByFilter" AND NOT "ByCalculation" AND NOT "IsActiveVersion"
            """, catalogId, ct));

        // Reemplazar el borrador mantiene la referencia de la versión activa y proyecta la fórmula del borrador.
        await InTenantAsync(isolated, tenantId, """
            UPDATE tenant."FormDefinitions" SET "Draft" = jsonb_build_object('questions', jsonb_build_array(
                jsonb_build_object('catalogId', @id::uuid, 'fieldId', @id::uuid),
                jsonb_build_object('type', 'Calculation', 'fieldId', gen_random_uuid(), 'label', 'Borrador',
                    'calculation', jsonb_build_object('tokens', jsonb_build_array(
                        jsonb_build_object('kind', 'CatalogField', 'fieldId', @id::uuid, 'catalogFieldId', @id::uuid))))))
            WHERE "Prefix" = 'PED' RETURNING 1;
            """, catalogId, ct);
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, calculate, catalogId, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """
            SELECT count(*) FROM tenant."FormCatalogFieldReferences"
            WHERE "CatalogId" = @id AND "ByCalculation" AND NOT "IsActiveVersion"
            """, catalogId, ct));

        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(before, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(first, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.True(await RlsForcedAsync(isolated, "FormRecordRowValues", ct));
        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task References_and_option_counters_backfill_and_track_writes_from_the_previous_release()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = isolated.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(isolated, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Proyección " + Guid.NewGuid().ToString("N")[..8], ct);

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeReferences, ct);

        var catalogId = Guid.NewGuid();
        await InTenantAsync(isolated, tenantId, """
            INSERT INTO tenant."FormCatalogs" ("Id", "TenantId", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
            VALUES (@id, @tenant, 'Talles', 'Manual', 'Text', true, now());
            INSERT INTO tenant."FormCatalogItems" ("Id", "TenantId", "CatalogId", "Position", "Code", "CodeNormalized", "Text", "IsActive", "ValueType", "FieldValuesJson", "CreatedAtUtc")
            VALUES (gen_random_uuid(), @tenant, @id, 0, 'S', 'S', 'Chico', true, 'Text', '{"color":"rojo","empty":"","null":null}', now());
            SELECT 1;
            """, catalogId, ct);
        var memberCatalogId = Guid.NewGuid();
        await InTenantAsync(isolated, tenantId, """
            INSERT INTO tenant."FormCatalogs" ("Id", "TenantId", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc", "Filters")
            VALUES (@id, @tenant, 'Miembros', 'Members', 'Text', true, now(), jsonb_build_object('conditions', jsonb_build_array(
                jsonb_build_object('column', 'role', 'values', jsonb_build_array(@tenant::uuid)),
                jsonb_build_object('column', 'company', 'values', jsonb_build_array(@id::uuid, 'inválido'))))) RETURNING 1;
            """, memberCatalogId, ct);
        await InTenantAsync(isolated, tenantId, """
            WITH definition AS (
                INSERT INTO tenant."FormDefinitions" ("Id", "TenantId", "CreatedAtUtc", "Name", "Prefix", "Audience", "Draft")
                VALUES (gen_random_uuid(), @tenant, now(), 'Formulario', 'ABC', 'OnBehalf',
                    jsonb_build_object('questions', jsonb_build_array(jsonb_build_object('catalogId', @id::uuid,
                        'fieldId', gen_random_uuid(), 'label', 'Talle',
                        'presentation', jsonb_build_object('title', jsonb_build_array('field:' || @id::uuid::text))),
                        jsonb_build_object('catalogId', @id::uuid)))) RETURNING "Id"
            ), version AS (
                INSERT INTO tenant."FormVersions" ("Id", "TenantId", "DefinitionId", "Number", "Name", "Audience", "Questions", "SubmitLabel", "ContentHash", "CreatedAtUtc", "CreatedByUserId")
                SELECT gen_random_uuid(), @tenant, "Id", 1, 'Formulario', 'OnBehalf',
                    jsonb_build_array(jsonb_build_object('catalogId', @id::uuid, 'fieldId', gen_random_uuid(), 'label', 'Talle publicado',
                        'recipientFilters', jsonb_build_array(jsonb_build_object('fieldId', @id::uuid)))),
                    'Enviar', 'hash', now(), gen_random_uuid() FROM definition RETURNING "Id", "DefinitionId"
            )
            INSERT INTO tenant."FormDefinitionStates" ("TenantId", "DefinitionId", "ActiveVersionId", "LastRecordNumber")
            SELECT @tenant, "DefinitionId", "Id", 0 FROM version RETURNING 1;
            """, catalogId, ct);

        // Este viaje de ida y vuelta prueba las proyecciones anteriores al historial irreversible de la 320.
        await migrator.MigrateAsync(BeforeHistory, ct);
        const string references = """SELECT count(*) FROM tenant."FormCatalogReferences" WHERE "CatalogId" = @id""";
        const string fieldReferences = """SELECT count(*) FROM tenant."FormCatalogFieldReferences" WHERE "CatalogId" = @id AND "CatalogFieldId" = @id""";
        Assert.True(await RlsForcedAsync(isolated, "FormCatalogReferences", ct));
        Assert.True(await RlsForcedAsync(isolated, "FormCatalogFieldReferences", ct));
        Assert.Equal(2L, await InTenantAsync(isolated, tenantId, references, catalogId, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, Guid.NewGuid(), references, catalogId, ct));
        Assert.Equal(2L, await InTenantAsync(isolated, tenantId, fieldReferences, catalogId, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, Guid.NewGuid(), fieldReferences, catalogId, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """
            SELECT count(*) FROM tenant."FormCatalogs" WHERE "Id" = @id AND "MemberFilterRoleIds" = ARRAY[@tenant::uuid]
                AND @id = ANY("MemberFilterCompanyIds") AND cardinality("MemberFilterCompanyIds") = 2
                AND array_position("MemberFilterCompanyIds", NULL::uuid) IS NOT NULL;
            """, memberCatalogId, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """
            SELECT count(*) FROM tenant."FormCatalogs" WHERE "Id" = @id AND "OptionCount" = 1 AND "ActiveOptionCount" = 1
                AND "FieldOptionCounts" = '{"color":1}';
            """, catalogId, ct));

        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """
            BEGIN;
            SAVEPOINT previous_release_save_changes;
            UPDATE tenant."FormDefinitions" SET "Draft" = '{"questions":[]}';
            UPDATE tenant."FormDefinitionStates" SET "DeactivatedAtUtc" = now();
            UPDATE tenant."FormCatalogItems" SET "FieldValuesJson" = '{"size":0}', "IsActive" = false WHERE "CatalogId" = @id;
            WITH saved AS (
                UPDATE tenant."FormCatalogs" SET "Description" = 'Edición de la versión anterior' WHERE "Id" = @id RETURNING xmin
            ) SELECT set_config('app.test_saved_catalog_version', xmin::text, false)::bigint FROM saved;
            UPDATE tenant."FormCatalogItems" SET "FieldValuesJson" = '{"size":0,"color":"azul"}' WHERE "CatalogId" = @id;
            RELEASE SAVEPOINT previous_release_save_changes;
            COMMIT;
            SELECT count(*) FROM tenant."FormCatalogs" WHERE "Id" = @id AND xmin::text = current_setting('app.test_saved_catalog_version');
            """, catalogId, ct, useLastResult: true));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, references, catalogId, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, fieldReferences, catalogId, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """
            SELECT count(*) FROM tenant."FormCatalogs" WHERE "Id" = @id AND "OptionCount" = 1 AND "ActiveOptionCount" = 0
                AND "FieldOptionCounts" = '{"size":1,"color":1}';
            """, catalogId, ct));

        await InTenantAsync(isolated, tenantId, """
            UPDATE tenant."FormDefinitions" SET "IsDeleted" = true, "DeletedAtUtc" = now();
            DELETE FROM tenant."FormCatalogItems" WHERE "CatalogId" = @id;
            SELECT 1;
            """, catalogId, ct);
        Assert.Equal(0L, await InTenantAsync(isolated, tenantId, references, catalogId, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, tenantId, fieldReferences, catalogId, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """
            SELECT count(*) FROM tenant."FormCatalogs" WHERE "Id" = @id AND "OptionCount" = 0 AND "ActiveOptionCount" = 0
                AND "FieldOptionCounts" = '{}';
            """, catalogId, ct));
        await migrator.MigrateAsync(BeforeReferences, ct);
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """
            SELECT count(*) FROM tenant."FormCatalogs" WHERE "Id" = @id;
            """, catalogId, ct));
    }

    [Fact]
    public async Task Down_refuses_to_lose_a_catalog_and_goes_back_and_up_without_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = isolated.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(isolated, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Migración de catálogos " + Guid.NewGuid().ToString("N")[..8], ct);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        // La reversión de E12/E13 se prueba antes de instalar la captura irreversible de altas.
        await migrator.MigrateAsync(BeforeHistory, ct);
        Guid catalogId;
        await using (await AuditChannelOnOldSchema.AddAsync(isolated, ct))
            catalogId = await CatalogWithAnOptionAsync(isolated, tenantId, withFieldValue: false, ct);
        await InTenantAsync(isolated, tenantId, """INSERT INTO tenant."FormWorkLeases" ("Id", "TenantId", "UserId", "Kind", "ExpiresAtUtc") VALUES (gen_random_uuid(), @tenant, @id, 'Export', now()) RETURNING 1""", owner.UserId, ct);

        // Con un catálogo guardado, el Down se niega: las tablas, el catálogo y su opción quedan, con la RLS forzada.
        var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(Before, ct));
        Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
        Assert.Contains(Catalogs, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """SELECT count(*) FROM tenant."FormCatalogItems" WHERE "CatalogId" = @id""", catalogId, ct));
        Assert.True(await RlsForcedAsync(isolated, "FormCatalogs", ct));

        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """WITH gone AS (DELETE FROM tenant."FormCatalogs" WHERE "Id" = @id RETURNING 1) SELECT count(*) FROM gone""", catalogId, ct));
        await migrator.MigrateAsync(Before, ct);
        Assert.DoesNotContain(Catalogs, await db.Database.GetAppliedMigrationsAsync(ct));

        await migrator.MigrateAsync(Catalogs, ct);
        Assert.Contains(Catalogs, await db.Database.GetAppliedMigrationsAsync(ct));
        foreach (var table in new[] { "FormCatalogs", "FormCatalogItems", "FormWorkLeases" })
            Assert.True(await RlsForcedAsync(isolated, table, ct), table);
        await using (var connection = new NpgsqlConnection(isolated.AdminConnectionString))
        {
            await connection.OpenAsync(ct);
            await using var deferred = new NpgsqlCommand("""
                SELECT count(*) FROM pg_constraint WHERE conrelid = 'tenant."FormCatalogItems"'::regclass AND condeferrable AND condeferred AND conname = ANY(@names)
                """, connection);
            deferred.Parameters.AddWithValue("names", new[] { UniqueKeys.FormCatalogItemCode, UniqueKeys.FormCatalogItemPosition });
            Assert.Equal(2L, await deferred.ExecuteScalarAsync(ct));
        }
        Assert.False(db.Database.HasPendingModelChanges());
    }

    /// <summary>
    /// La de los campos (E13) de ida y vuelta: el Down se niega con un campo, con un valor o con una presentación que no es la de
    /// siempre, cada uno solo, antes de cualquier DDL y con la RLS forzada en las dos tablas; sin ellos vuelve atrás sin tocar el
    /// catálogo ni su opción, y al subir otra vez la fila toma los valores por defecto, con su GIN <c>jsonb_path_ops</c>.
    /// </summary>
    [Fact]
    public async Task Fields_down_refuses_to_lose_a_field_a_value_or_a_presentation_and_goes_back_and_up_without_them()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForMigrationBeforeBankEntities();
        await isolated.InitializeAsync();
        using var client = isolated.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(isolated, client, ct);
        var tenantId = await OrganizationJourney.StageAsync(isolated, owner, "Migración de campos " + Guid.NewGuid().ToString("N")[..8], ct);
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        // La reversión de E12/E13 se prueba antes de instalar la captura irreversible de altas.
        await migrator.MigrateAsync(BeforeHistory, ct);
        Guid catalogId;
        await using (await AuditChannelOnOldSchema.AddAsync(isolated, ct))
            catalogId = await CatalogWithAnOptionAsync(isolated, tenantId, withFieldValue: true, ct);

        // Después de cada negativa queda una sola de las tres cosas: los valores, una presentación propia y los campos.
        string[] onlyOneLeft =
        [
            """WITH c AS (UPDATE tenant."FormCatalogs" SET "FieldsJson" = '[]', "Presentation" = DEFAULT WHERE "Id" = @id RETURNING 1) SELECT count(*) FROM c""",
            """WITH c AS (UPDATE tenant."FormCatalogs" SET "Presentation" = '{"title":["code"],"description":[]}' WHERE "Id" = @id RETURNING 1), i AS (UPDATE tenant."FormCatalogItems" SET "FieldValuesJson" = DEFAULT WHERE "CatalogId" = @id RETURNING 1) SELECT (SELECT count(*) FROM c) * (SELECT count(*) FROM i)""",
            """WITH c AS (UPDATE tenant."FormCatalogs" SET "FieldsJson" = '[{"key":"color"}]', "Presentation" = DEFAULT WHERE "Id" = @id RETURNING 1) SELECT count(*) FROM c""",
            """WITH c AS (UPDATE tenant."FormCatalogs" SET "FieldsJson" = DEFAULT WHERE "Id" = @id RETURNING 1) SELECT count(*) FROM c""",
        ];
        foreach (var next in onlyOneLeft)
        {
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(BeforeFields, ct));
            Assert.Equal(PostgresErrorCodes.RaiseException, refused.SqlState);
            Assert.Contains(Fields, await db.Database.GetAppliedMigrationsAsync(ct));
            Assert.True(await RlsForcedAsync(isolated, "FormCatalogs", ct));
            Assert.True(await RlsForcedAsync(isolated, "FormCatalogItems", ct));
            Assert.Equal(1L, await InTenantAsync(isolated, tenantId, next, catalogId, ct));
        }

        await migrator.MigrateAsync(BeforeFields, ct);
        Assert.DoesNotContain(Fields, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.Equal(0L, await AdminScalarAsync(isolated, FieldColumnsSql, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """SELECT count(*) FROM tenant."FormCatalogItems" WHERE "CatalogId" = @id""", catalogId, ct));

        await migrator.MigrateAsync(Fields, ct);
        Assert.Contains(Fields, await db.Database.GetAppliedMigrationsAsync(ct));
        Assert.Equal(3L, await AdminScalarAsync(isolated, FieldColumnsSql, ct));
        Assert.Equal(1L, await InTenantAsync(isolated, tenantId, """
            SELECT count(*) FROM tenant."FormCatalogs" c JOIN tenant."FormCatalogItems" i ON i."CatalogId" = c."Id" WHERE c."Id" = @id AND c."FieldsJson" = '[]' AND c."Presentation" = '{"title":["text"],"description":["detail"]}' AND i."FieldValuesJson" = '{}'
            """, catalogId, ct));
        Assert.Equal(1L, await AdminScalarAsync(isolated, """
            SELECT count(*) FROM pg_indexes WHERE schemaname = 'tenant' AND tablename = 'FormCatalogItems' AND indexname = 'IX_FormCatalogItems_FieldValuesJson' AND indexdef LIKE '%USING gin ("FieldValuesJson" jsonb_path_ops)%'
            """, ct));
        foreach (var table in new[] { "FormCatalogs", "FormCatalogItems" })
            Assert.True(await RlsForcedAsync(isolated, table, ct), table);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private const string FieldColumnsSql = """
        SELECT count(*) FROM information_schema.columns WHERE table_schema = 'tenant' AND ((table_name = 'FormCatalogs' AND column_name IN ('FieldsJson', 'Presentation')) OR (table_name = 'FormCatalogItems' AND column_name = 'FieldValuesJson'))
        """;

    private static async Task<long> AdminScalarAsync(ApiFactory factory, string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<Guid> CatalogWithAnOptionAsync(ApiFactory factory, Guid tenantId, bool withFieldValue, CancellationToken ct)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var catalog = FormCatalog.CreateManual("Talles", null, FormCatalogValueType.Text);
        var item = FormCatalogItem.Create(catalog, 0, "S", "Chico", null, null, true, 0).Value;
        if (withFieldValue)
        {
            var color = catalog.ChangeFields([new FormCatalogFieldDraft(null, null, "Color", FormCatalogFieldType.Text, null, false, false,
                null, null, null)], name => name).Value[0];
            Assert.True(catalog.ChangePresentation(new FormCatalogPresentation([FormCatalogPresentation.Field(color.Id)], [])).IsSuccess);
            Assert.True(item.SetFieldValues(catalog, 0, new Dictionary<Guid, JsonElement?> { [color.Id] = JsonSerializer.SerializeToElement("Rojo") }).IsSuccess);
        }

        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var repository = services.GetRequiredService<IFormCatalogRepository>();
            repository.Add(catalog);
            repository.Add(item);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, ct);
        Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        return catalog.Id;
    }

    private static async Task<bool> RlsForcedAsync(ApiFactory factory, string table, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand($"SELECT relforcerowsecurity FROM pg_class WHERE oid = 'tenant.\"{table}\"'::regclass", connection);
        return (bool)(await command.ExecuteScalarAsync(ct))!;
    }

    // El dueño también pasa por la RLS forzada: para ver o tocar una fila entra a su organización, como la app.
    private static async Task<long> InTenantAsync(ApiFactory factory, Guid tenantId, string sql, Guid id, CancellationToken ct,
        bool useLastResult = false)
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(ct);
        await using (var enter = new NpgsqlCommand("SELECT set_config('app.tenant_id', @tenant, false)", connection))
        {
            enter.Parameters.AddWithValue("tenant", tenantId.ToString());
            await enter.ExecuteNonQueryAsync(ct);
        }
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("tenant", tenantId);
        if (!useLastResult) return Convert.ToInt64(await command.ExecuteScalarAsync(ct), System.Globalization.CultureInfo.InvariantCulture);

        long result = 0;
        await using var reader = await command.ExecuteReaderAsync(ct);
        do
        {
            if (await reader.ReadAsync(ct)) result = reader.GetInt64(0);
        }
        while (await reader.NextResultAsync(ct));
        return result;
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new InvalidOperationException("No tenant.");
    }
}
