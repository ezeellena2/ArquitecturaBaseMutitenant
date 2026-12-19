using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormCatalogUseBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // Se recorre la PK (TenantId, Id) en lotes, aun para definiciones borradas y versiones retiradas.
            // Los valores de respuestas y datos personales se comprueban por sus índices (TenantId, CatalogId, ...).
            const string start = """DO $backfill$ DECLARE org uuid; last_id uuid; previous_scope text := current_setting('app.tenant_id', true); BEGIN""" +
                """ FOR org IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' ORDER BY "Id" LOOP""" +
                """ PERFORM set_config('app.tenant_id', org::text, true); last_id := NULL; LOOP""" +
                """ WITH batch AS MATERIALIZED (SELECT """;
            const string page = """ WHERE "TenantId" = org AND "Id" >= coalesce(last_id, '00000000-0000-0000-0000-000000000000'::uuid) AND "Id" IS DISTINCT FROM last_id ORDER BY "Id" LIMIT 256),""" +
                """ saved AS (INSERT INTO tenant."FormCatalogUses" ("TenantId", "CatalogId") SELECT DISTINCT org, found.id FROM batch""";
            const string finish = """ WHERE found.id IS NOT NULL ORDER BY 2 ON CONFLICT DO NOTHING)""" +
                """ SELECT "Id" INTO last_id FROM batch ORDER BY "Id" DESC LIMIT 1; EXIT WHEN NOT FOUND; END LOOP; END LOOP;""" +
                """ PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END $backfill$;""";
            const string extract = """ CROSS JOIN LATERAL tenant.form_used_catalogs(org, batch.doc) AS found(id)""";
            migrationBuilder.Sql(start + """ "Id", "Draft" AS doc FROM tenant."FormDefinitions" """ + page + extract + finish);
            migrationBuilder.Sql(start + """ "Id", jsonb_build_object('questions', "Questions", 'reading', "Reading") AS doc FROM tenant."FormVersions" """ + page + extract + finish);
            migrationBuilder.Sql(start + """ "Id", jsonb_build_object('questions', "Questions", 'revisions', "Rules") AS doc FROM tenant."FormRuleSets" """ + page + extract + finish);
            migrationBuilder.Sql(start + """ "Id", jsonb_build_object('revisions', "Suggestions", 'editor', "EditorSnapshot") AS doc FROM tenant."FormSuggestionSets" """ + page + extract + finish);
            migrationBuilder.Sql(start + """ "Id", "FieldsJson" AS items FROM tenant."FormCatalogs" """ + page +
                """ CROSS JOIN LATERAL (SELECT * FROM tenant.form_used_catalogs(org, jsonb_build_object('catalogFields', batch.items))""" +
                """ UNION ALL SELECT batch."Id" WHERE EXISTS (SELECT 1 FROM tenant."FormPersonDataDefinitions" WHERE "TenantId" = org AND "CatalogId" = batch."Id")""" +
                """ OR EXISTS (SELECT 1 FROM tenant."FormRecordValues" WHERE "TenantId" = org AND "CatalogId" = batch."Id")""" +
                """ OR EXISTS (SELECT 1 FROM tenant."FormRecordRowValues" WHERE "TenantId" = org AND "CatalogId" = batch."Id")) AS found(id)""" + finish);
            migrationBuilder.Sql(start + """ "Id", "CreatedId", "Kind" FROM (SELECT "TenantId", "ProposalId" AS "Id", "CreatedId", "Kind" FROM tenant."FormAuthoringOutcomes") receipts """ + page +
                """ CROSS JOIN LATERAL (SELECT batch."CreatedId" WHERE batch."Kind" = 'CatalogImport') AS found(id)""" + finish);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // No borrar evidencia. La migración anterior impide retirar el historial si contiene marcas.
        }
    }
}
