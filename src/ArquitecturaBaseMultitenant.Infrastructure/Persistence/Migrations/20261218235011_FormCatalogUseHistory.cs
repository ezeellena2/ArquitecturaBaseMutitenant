using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormCatalogUseHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.CreateTable(
                name: "FormCatalogUses",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormCatalogUses", x => new { x.TenantId, x.CatalogId });
                    table.ForeignKey(
                        name: "FK_FormCatalogUses_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.EnableTenantRls("tenant", "FormCatalogUses");
            migrationBuilder.PreventUpdateDelete("tenant", "FormCatalogUses");
            migrationBuilder.Sql("""GRANT SELECT, INSERT ON TABLE tenant."FormCatalogUses" TO mt_app;""");

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.form_option_catalog(org uuid, choice uuid) RETURNS uuid LANGUAGE sql STABLE STRICT AS $fn$""" +
                """ SELECT "CatalogId" FROM tenant."FormCatalogItems" WHERE "TenantId" = org AND "Id" = choice $fn$;""");

            // Solo rutas tipadas. Las etiquetas y condiciones de texto pueden contener cualquier UUID.
            // El dueño de una opción se resuelve por la PK (TenantId, Id), incluso si está inactiva.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.form_used_catalogs(org uuid, doc jsonb) RETURNS SETOF uuid LANGUAGE sql STABLE STRICT AS $fn$""" +
                """ WITH ids AS (""" +
                """ SELECT jsonb_path_query(doc, '$.questions[*].catalogId') AS value""" +
                """ UNION ALL SELECT jsonb_path_query(doc, '$.reading.fields[*].catalogMatch.catalogId')""" +
                """ UNION ALL SELECT jsonb_path_query(doc, '$.sourceTemplateCatalogs.*')""" +
                """ UNION ALL SELECT jsonb_path_query(doc, '$.catalogFields[*].sourceCatalogId')),""" +
                """ choices AS (""" +
                """ SELECT jsonb_path_query(doc, '$.questions[*].visibleIf[*] ? (@.operator == "in" || @.operator == "anyOf")') AS entry""" +
                """ UNION ALL SELECT jsonb_path_query(doc, '$.revisions[*].conditions[*] ? (@.operator == "in" || @.operator == "anyOf")')""" +
                """ UNION ALL SELECT jsonb_path_query(doc, '$.revisions[*].selectedOptions[*]')""" +
                """ UNION ALL SELECT jsonb_path_query(doc, '$.editor.source.selectedOptions[*]')),""" +
                """ local_fields AS (""" +
                """ SELECT jsonb_path_query(doc, '$.questions[*] ? (@.options.type() == "array" && @.options.size() > 0).fieldId') AS field_id""" +
                """ UNION ALL SELECT jsonb_path_query(doc, '$.editor.source.questions[*] ? (@.choices.type() == "array" && @.choices.size() > 0).fieldId')),""" +
                """ options AS (SELECT jsonb_path_query(coalesce(entry -> 'values', entry -> 'id'), '$[*]') AS value FROM choices""" +
                """ WHERE NOT EXISTS (SELECT 1 FROM local_fields WHERE field_id = entry -> 'fieldId'))""" +
                """ SELECT tenant.form_catalog_reference_uuid(value #>> '{}') FROM ids""" +
                """ UNION ALL SELECT tenant.form_option_catalog(org, tenant.form_catalog_reference_uuid(value #>> '{}'))""" +
                """ FROM (SELECT DISTINCT value FROM options) chosen $fn$;""");

            // OLD protege también una referencia que desaparece entre instalar los triggers y reconstruir.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.remember_form_catalog_use() RETURNS trigger LANGUAGE plpgsql AS $fn$""" +
                """ DECLARE prior jsonb; current_doc jsonb; BEGIN""" +
                """ IF TG_TABLE_NAME = 'FormDefinitions' THEN prior := OLD."Draft"; current_doc := NEW."Draft";""" +
                """ ELSIF TG_TABLE_NAME = 'FormVersions' THEN""" +
                """ prior := jsonb_build_object('questions', OLD."Questions", 'reading', OLD."Reading");""" +
                """ current_doc := jsonb_build_object('questions', NEW."Questions", 'reading', NEW."Reading");""" +
                """ ELSIF TG_TABLE_NAME = 'FormRuleSets' THEN""" +
                """ prior := jsonb_build_object('questions', OLD."Questions", 'revisions', OLD."Rules");""" +
                """ current_doc := jsonb_build_object('questions', NEW."Questions", 'revisions', NEW."Rules");""" +
                """ ELSIF TG_TABLE_NAME = 'FormSuggestionSets' THEN""" +
                """ prior := jsonb_build_object('revisions', OLD."Suggestions", 'editor', OLD."EditorSnapshot");""" +
                """ current_doc := jsonb_build_object('revisions', NEW."Suggestions", 'editor', NEW."EditorSnapshot");""" +
                """ ELSE prior := jsonb_build_object('catalogFields', OLD."FieldsJson");""" +
                """ current_doc := jsonb_build_object('catalogFields', NEW."FieldsJson"); END IF;""" +
                """ INSERT INTO tenant."FormCatalogUses" ("TenantId", "CatalogId")""" +
                """ SELECT DISTINCT change.org, found.id FROM (VALUES (OLD."TenantId", prior), (NEW."TenantId", current_doc)) AS change(org, doc)""" +
                """ CROSS JOIN LATERAL tenant.form_used_catalogs(change.org, change.doc) AS found(id)""" +
                """ WHERE found.id IS NOT NULL ORDER BY 1, 2 ON CONFLICT DO NOTHING; RETURN NULL; END $fn$;""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_use AFTER INSERT OR UPDATE OF "Draft" OR DELETE ON tenant."FormDefinitions" FOR EACH ROW EXECUTE FUNCTION tenant.remember_form_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_use AFTER INSERT OR UPDATE OF "Questions", "Reading" OR DELETE ON tenant."FormVersions" FOR EACH ROW EXECUTE FUNCTION tenant.remember_form_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_use AFTER INSERT OR UPDATE OF "Questions", "Rules" OR DELETE ON tenant."FormRuleSets" FOR EACH ROW EXECUTE FUNCTION tenant.remember_form_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_use AFTER INSERT OR UPDATE OF "Suggestions", "EditorSnapshot" OR DELETE ON tenant."FormSuggestionSets" FOR EACH ROW EXECUTE FUNCTION tenant.remember_form_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_use AFTER INSERT OR UPDATE OF "FieldsJson" OR DELETE ON tenant."FormCatalogs" FOR EACH ROW EXECUTE FUNCTION tenant.remember_form_catalog_use();""");

            // En respuestas simples y en filas, filtrar antes de ejecutar la función para no pagarla por cada texto.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.remember_direct_catalog_use() RETURNS trigger LANGUAGE plpgsql AS $fn$""" +
                """ DECLARE prior uuid; current_id uuid; BEGIN""" +
                """ IF TG_TABLE_NAME = 'FormAuthoringOutcomes' THEN""" +
                """ IF OLD."Kind" = 'CatalogImport' THEN prior := OLD."CreatedId"; END IF;""" +
                """ IF NEW."Kind" = 'CatalogImport' THEN current_id := NEW."CreatedId"; END IF;""" +
                """ ELSE prior := OLD."CatalogId"; current_id := NEW."CatalogId"; END IF;""" +
                """ INSERT INTO tenant."FormCatalogUses" ("TenantId", "CatalogId")""" +
                """ SELECT org, id FROM (VALUES (OLD."TenantId", prior), (NEW."TenantId", current_id)) AS refs(org, id)""" +
                """ WHERE id IS NOT NULL ORDER BY org, id ON CONFLICT DO NOTHING; RETURN NULL; END $fn$;""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_use AFTER INSERT OR UPDATE OF "Kind", "CreatedId" OR DELETE ON tenant."FormAuthoringOutcomes" FOR EACH ROW EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_insert AFTER INSERT ON tenant."FormPersonDataDefinitions" FOR EACH ROW WHEN (NEW."CatalogId" IS NOT NULL) EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_update AFTER UPDATE OF "CatalogId" ON tenant."FormPersonDataDefinitions" FOR EACH ROW WHEN (OLD."CatalogId" IS DISTINCT FROM NEW."CatalogId") EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_delete AFTER DELETE ON tenant."FormPersonDataDefinitions" FOR EACH ROW WHEN (OLD."CatalogId" IS NOT NULL) EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_insert AFTER INSERT ON tenant."FormRecordValues" FOR EACH ROW WHEN (NEW."CatalogId" IS NOT NULL) EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_update AFTER UPDATE OF "CatalogId" ON tenant."FormRecordValues" FOR EACH ROW WHEN (OLD."CatalogId" IS DISTINCT FROM NEW."CatalogId") EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_delete AFTER DELETE ON tenant."FormRecordValues" FOR EACH ROW WHEN (OLD."CatalogId" IS NOT NULL) EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_insert AFTER INSERT ON tenant."FormRecordRowValues" FOR EACH ROW WHEN (NEW."CatalogId" IS NOT NULL) EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_update AFTER UPDATE OF "CatalogId" ON tenant."FormRecordRowValues" FOR EACH ROW WHEN (OLD."CatalogId" IS DISTINCT FROM NEW."CatalogId") EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""CREATE TRIGGER remember_catalog_delete AFTER DELETE ON tenant."FormRecordRowValues" FOR EACH ROW WHEN (OLD."CatalogId" IS NOT NULL) EXECUTE FUNCTION tenant.remember_direct_catalog_use();""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormCatalogUses" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormCatalogUses" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormCatalogUses") THEN RAISE EXCEPTION 'FormCatalogUses cannot be reverted with saved usage history'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormCatalogUses" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_delete ON tenant."FormPersonDataDefinitions";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_update ON tenant."FormPersonDataDefinitions";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_insert ON tenant."FormPersonDataDefinitions";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_delete ON tenant."FormRecordValues";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_update ON tenant."FormRecordValues";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_insert ON tenant."FormRecordValues";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_delete ON tenant."FormRecordRowValues";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_update ON tenant."FormRecordRowValues";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_insert ON tenant."FormRecordRowValues";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_use ON tenant."FormAuthoringOutcomes";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.remember_direct_catalog_use();""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_use ON tenant."FormCatalogs";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_use ON tenant."FormRuleSets";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_use ON tenant."FormVersions";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_use ON tenant."FormDefinitions";""");
            migrationBuilder.Sql("""DROP TRIGGER remember_catalog_use ON tenant."FormSuggestionSets";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.remember_form_catalog_use();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.form_used_catalogs(uuid, jsonb);""");

            migrationBuilder.Sql("""DROP FUNCTION tenant.form_option_catalog(uuid, uuid);""");

            migrationBuilder.DropTable(
                name: "FormCatalogUses",
                schema: "tenant");
        }
    }
}
