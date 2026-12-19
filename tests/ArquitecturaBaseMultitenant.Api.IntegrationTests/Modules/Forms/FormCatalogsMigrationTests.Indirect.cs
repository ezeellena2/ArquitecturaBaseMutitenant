using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed partial class FormCatalogsMigrationTests
{
    [Fact]
    public async Task Indirect_evidence_is_recovered_and_captured_without_guessing_from_labels_or_ownership()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (browser, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Antes de capturar");
        using var owner = browser;
        var (otherBrowser, live, _) = await FormsTestData.BusinessAsync(isolated, "Con captura");
        using var other = otherBrowser;
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(isolated.AdminConnectionString);
        options.UseOpenIddict<Guid>();
        await using var db = new ApplicationDbContext(options.Options, new NoTenant());
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync(BeforeHistory, ct);

        // La misma opción en dos organizaciones pertenece a catálogos distintos.
        var option = Guid.CreateVersion7();
        await InTenantAsync(isolated, tenant, IndirectSources, option, ct);
        await migrator.MigrateAsync(cancellationToken: ct);
        await InTenantAsync(isolated, live, IndirectSources, option, ct);

        foreach (var organization in new[] { tenant, live })
        {
            const string expected = """
                SELECT count(*) FROM tenant."FormCatalogUses" u JOIN tenant."FormCatalogs" c
                  ON (c."TenantId", c."Id") = (u."TenantId", u."CatalogId")
                WHERE c."TenantId" = @tenant AND c."Name" IN ('Lectura', 'Versión', 'Copia', 'Importación', 'Sugerencia', 'Regla', 'Selección', 'Visibilidad', 'Simple', 'Fila', 'Elegida');
                """;
            Assert.Equal(11L, await InTenantAsync(isolated, organization, expected, option, ct));
            Assert.Equal(11L, await InTenantAsync(isolated, organization, """SELECT count(*) FROM tenant."FormCatalogUses" """, option, ct));
        }
    }

    [Fact]
    public async Task Local_question_choices_are_not_catalog_options_even_when_an_id_coincides()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var isolated = ApiFactory.ForSchemaMigration();
        await isolated.InitializeAsync();
        var (browser, tenant, _) = await FormsTestData.BusinessAsync(isolated, "Opción local");
        using var owner = browser;
        var catalog = await FormsTestData.CreateManualAsync(isolated, tenant, "Ajeno a la pregunta", ("A", "Centro"));

        const string local = """
            WITH option AS (
                SELECT "Id" AS choice, gen_random_uuid() AS field FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "CatalogId" = @id
            ), form AS (
                INSERT INTO tenant."FormDefinitions" ("TenantId", "Id", "CreatedAtUtc", "Name", "Prefix", "Audience", "Draft")
                SELECT @tenant, gen_random_uuid(), now(), 'Origen', 'ORI', 'Both', jsonb_build_object('questions', jsonb_build_array(
                    jsonb_build_object('fieldId', field, 'options', jsonb_build_array(jsonb_build_object('choiceId', choice))),
                    jsonb_build_object('visibleIf', jsonb_build_array(jsonb_build_object('fieldId', field, 'operator', 'in',
                        'values', jsonb_build_array(choice)))))) FROM option RETURNING "Id"
            )
            INSERT INTO tenant."FormSuggestionSets" ("Id", "TenantId", "DefinitionId", "Revision", "Suggestions", "EditorSnapshot", "CreatedAtUtc", "CreatedByUserId")
            SELECT gen_random_uuid(), @tenant, form."Id", 1, jsonb_build_array(jsonb_build_object('conditions', jsonb_build_array(
                jsonb_build_object('fieldId', field, 'operator', 'in', 'values', jsonb_build_array(choice))))),
                jsonb_build_object('source', jsonb_build_object('selectedOptions', jsonb_build_array(jsonb_build_object('id', choice, 'fieldId', field)),
                    'questions', jsonb_build_array(jsonb_build_object('fieldId', field, 'choices', jsonb_build_array(jsonb_build_object('choiceId', choice)))))),
                now(), gen_random_uuid() FROM form CROSS JOIN option RETURNING 1;
            """;
        Assert.Equal(1L, await InTenantAsync(isolated, tenant, local, catalog.Id, ct));
        Assert.Equal(0L, await InTenantAsync(isolated, tenant, HistoryCount, catalog.Id, ct));
    }

    private const string IndirectSources = """
        INSERT INTO tenant."FormCatalogs" ("TenantId", "Id", "Name", "Source", "ValueType", "IsActive", "CreatedAtUtc")
        SELECT @tenant, gen_random_uuid(), name, 'Manual', 'Text', true, now()
        FROM unnest(ARRAY['Lectura','Versión','Copia','Importación','Sugerencia','Regla','Selección','Visibilidad','Simple','Fila','Elegida','Propio']) name;

        INSERT INTO tenant."FormCatalogItems" ("TenantId", "Id", "CatalogId", "Position", "Code", "CodeNormalized", "Text", "IsActive", "ValueType", "CreatedAtUtc")
        SELECT @tenant, CASE WHEN "Name" = 'Sugerencia' THEN @id ELSE gen_random_uuid() END,
            "Id", 0, "Name", "Name", "Name", false, 'Text', now() FROM tenant."FormCatalogs" WHERE "TenantId" = @tenant;

        INSERT INTO tenant."FormDefinitions" ("TenantId", "Id", "CreatedAtUtc", "Name", "Prefix", "Audience", "Draft")
        SELECT @tenant, gen_random_uuid(), now(), 'Origen', 'ORI', 'Both',
            jsonb_build_object('reading', jsonb_build_object('fields', jsonb_build_array(jsonb_build_object(
                'catalogMatch', jsonb_build_object('catalogId', "Id")))),
                'sourceTemplateCatalogs', jsonb_build_object(gen_random_uuid()::text, (SELECT "Id" FROM tenant."FormCatalogs" WHERE "TenantId" = @tenant AND "Name" = 'Copia')),
                'questions', jsonb_build_array(jsonb_build_object('visibleIf', jsonb_build_array(jsonb_build_object(
                    'operator', 'anyOf', 'values', jsonb_build_array((SELECT "Id" FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "Code" = 'Visibilidad')))))))
        FROM tenant."FormCatalogs" WHERE "TenantId" = @tenant AND "Name" = 'Lectura';

        INSERT INTO tenant."FormVersions" ("Id", "TenantId", "DefinitionId", "Number", "Name", "Audience", "Questions", "Reading",
            "SubmitLabel", "ContentHash", "CreatedAtUtc", "CreatedByUserId")
        SELECT gen_random_uuid(), @tenant, "Id", 1, 'Anterior', 'Both', '[]', jsonb_build_object('fields', jsonb_build_array(
            jsonb_build_object('catalogMatch', jsonb_build_object('catalogId', (SELECT "Id" FROM tenant."FormCatalogs" WHERE "TenantId" = @tenant AND "Name" = 'Versión'))))),
            'Enviar', 'hash', now(), gen_random_uuid() FROM tenant."FormDefinitions" WHERE "TenantId" = @tenant AND "Prefix" = 'ORI';

        INSERT INTO tenant."FormRecords" ("TenantId", "Id", "DefinitionId", "VersionId", "Number", "SourceKey", "Channel",
            "RespondentKind", "RespondentCompanyIds", "SubmittedAtUtc", "CreatedAtUtc")
        SELECT @tenant, gen_random_uuid(), "DefinitionId", "Id", 1, 'web:test', 'web', 'Member', ARRAY[]::uuid[], now(), now()
        FROM tenant."FormVersions" WHERE "TenantId" = @tenant AND "Name" = 'Anterior';
        INSERT INTO tenant."FormRecordValues" ("TenantId", "RecordId", "FieldId", "Position", "Type", "CatalogId", "ChoiceId", "ChoiceLabel")
        SELECT @tenant, r."Id", gen_random_uuid(), 0, 'Choice', i."CatalogId", i."Id", i."Text"
        FROM tenant."FormRecords" r JOIN tenant."FormCatalogItems" i ON i."TenantId" = r."TenantId" WHERE r."TenantId" = @tenant AND i."Code" = 'Simple';
        INSERT INTO tenant."FormRecordRowValues" ("TenantId", "RecordId", "BlockFieldId", "RowPosition", "FieldId", "Type", "CatalogId", "ChoiceId", "ChoiceLabel")
        SELECT @tenant, r."Id", gen_random_uuid(), 0, gen_random_uuid(), 'Choice', i."CatalogId", i."Id", i."Text"
        FROM tenant."FormRecords" r JOIN tenant."FormCatalogItems" i ON i."TenantId" = r."TenantId" WHERE r."TenantId" = @tenant AND i."Code" = 'Fila';

        INSERT INTO tenant."FormRuleSets" ("Id", "TenantId", "DefinitionId", "Revision", "Rules", "Questions", "CreatedAtUtc", "CreatedByUserId")
        SELECT gen_random_uuid(), @tenant, "Id", 1, jsonb_build_array(jsonb_build_object('conditions', jsonb_build_array(
            jsonb_build_object('operator', 'in', 'values', jsonb_build_array((SELECT "Id" FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "Code" = 'Regla'))),
            jsonb_build_object('operator', 'equals', 'values', jsonb_build_array((SELECT "Id" FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "Code" = 'Propio')))),
            'selectedOptions', jsonb_build_array(jsonb_build_object('id', (SELECT "Id" FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "Code" = 'Elegida'))))),
            '[]', now(), gen_random_uuid() FROM tenant."FormDefinitions" WHERE "TenantId" = @tenant AND "Prefix" = 'ORI';

        INSERT INTO tenant."FormSuggestionSets" ("Id", "TenantId", "DefinitionId", "Revision", "Suggestions", "EditorSnapshot", "CreatedAtUtc", "CreatedByUserId")
        SELECT gen_random_uuid(), @tenant, "Id", 1, jsonb_build_array(jsonb_build_object('conditions', jsonb_build_array(
            jsonb_build_object('fieldId', @id::uuid, 'operator', 'in', 'values', jsonb_build_array(@id::uuid, 'inválido'))))),
            jsonb_build_object('source', jsonb_build_object(
                'questions', jsonb_build_array(jsonb_build_object('fieldId', @id::uuid, 'choices', null, 'hasCatalogOptions', true)),
                'selectedOptions', jsonb_build_array(jsonb_build_object(
                'id', (SELECT "Id" FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "Code" = 'Selección'),
                'label', (SELECT "Id" FROM tenant."FormCatalogItems" WHERE "TenantId" = @tenant AND "Code" = 'Propio'))))), now(), gen_random_uuid()
        FROM tenant."FormDefinitions" WHERE "TenantId" = @tenant AND "Prefix" = 'ORI';

        INSERT INTO tenant."FormAuthoringOutcomes" ("TenantId", "ProposalId", "CreatedId", "Kind", "TurnId", "Provenance")
        SELECT @tenant, gen_random_uuid(), "Id", CASE WHEN "Name" = 'Importación' THEN 'CatalogImport' ELSE 'Catalog' END,
            gen_random_uuid(), '{}' FROM tenant."FormCatalogs" WHERE "TenantId" = @tenant AND "Name" IN ('Importación', 'Propio');
        SELECT 1;
        """;
}
