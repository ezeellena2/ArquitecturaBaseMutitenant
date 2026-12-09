using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Agrega proyecciones de catálogo mantenidas por PostgreSQL durante la convivencia de versiones (ADR 0060).</summary>
    public partial class FormCatalogReferencesAndCounters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AddColumn<int>(
                name: "ActiveOptionCount",
                schema: "tenant",
                table: "FormCatalogs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "FieldOptionCounts",
                schema: "tenant",
                table: "FormCatalogs",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<int>(
                name: "OptionCount",
                schema: "tenant",
                table: "FormCatalogs",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "FormCatalogReferences",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogId = table.Column<Guid>(type: "uuid", nullable: false),
                    FormId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsActiveVersion = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormCatalogReferences", x => new { x.TenantId, x.CatalogId, x.FormId, x.IsActiveVersion });
                    table.ForeignKey(
                        name: "FK_FormCatalogReferences_FormDefinitions_TenantId_FormId",
                        columns: x => new { x.TenantId, x.FormId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormCatalogReferences_TenantId_FormId",
                schema: "tenant",
                table: "FormCatalogReferences",
                columns: new[] { "TenantId", "FormId" });

            migrationBuilder.EnableTenantRls("tenant", "FormCatalogReferences");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, DELETE ON tenant."FormCatalogReferences" TO mt_app;""");

            // El trigger y el backfill se serializan por formulario. El lock no toma el estado que actualiza la numeración.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.refresh_form_catalog_references(scope_id uuid, form_id uuid) RETURNS void LANGUAGE plpgsql AS $function$""" +
                """ BEGIN PERFORM pg_advisory_xact_lock(hashtextextended('form-catalog-references:' || scope_id::text || ':' || form_id::text, 0));""" +
                """ DELETE FROM tenant."FormCatalogReferences" WHERE "TenantId" = scope_id AND "FormId" = form_id;""" +
                """ INSERT INTO tenant."FormCatalogReferences" ("TenantId", "CatalogId", "FormId", "IsActiveVersion")""" +
                """ SELECT DISTINCT scope_id, found.catalog_id, form_id, branch.active""" +
                """ FROM tenant."FormDefinitions" AS d""" +
                """ LEFT JOIN tenant."FormDefinitionStates" AS s ON s."TenantId" = d."TenantId" AND s."DefinitionId" = d."Id" """ +
                """ LEFT JOIN tenant."FormVersions" AS v ON v."TenantId" = d."TenantId" AND v."DefinitionId" = d."Id" AND v."Id" = s."ActiveVersionId" """ +
                """ CROSS JOIN LATERAL (VALUES (false, d."Draft" -> 'questions'), (true, v."Questions")) AS branch(active, questions)""" +
                """ CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(branch.questions) = 'array' THEN branch.questions ELSE '[]'::jsonb END) AS question(value)""" +
                """ CROSS JOIN LATERAL (SELECT CASE WHEN btrim(question.value ->> 'catalogId') ~* '^([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|[0-9a-f]{32})$' THEN btrim(question.value ->> 'catalogId')::uuid END AS catalog_id) AS found""" +
                """ WHERE d."TenantId" = scope_id AND d."Id" = form_id AND NOT d."IsDeleted" AND found.catalog_id IS NOT NULL; END; $function$;""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.sync_form_draft_catalog_references() RETURNS trigger LANGUAGE plpgsql AS $function$""" +
                """ BEGIN IF TG_OP = 'INSERT' OR OLD."Draft" IS DISTINCT FROM NEW."Draft" OR OLD."IsDeleted" IS DISTINCT FROM NEW."IsDeleted" THEN""" +
                """ PERFORM tenant.refresh_form_catalog_references(NEW."TenantId", NEW."Id"); END IF; RETURN NULL; END; $function$;""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.sync_form_active_catalog_references() RETURNS trigger LANGUAGE plpgsql AS $function$""" +
                """ BEGIN IF (TG_OP = 'INSERT' AND NEW."ActiveVersionId" IS NOT NULL) OR (TG_OP = 'UPDATE' AND OLD."ActiveVersionId" IS DISTINCT FROM NEW."ActiveVersionId") THEN""" +
                """ PERFORM tenant.refresh_form_catalog_references(NEW."TenantId", NEW."DefinitionId"); END IF; RETURN NULL; END; $function$;""");
            migrationBuilder.Sql("""CREATE TRIGGER sync_form_draft_catalog_references AFTER INSERT OR UPDATE OF "Draft", "IsDeleted" ON tenant."FormDefinitions" FOR EACH ROW EXECUTE FUNCTION tenant.sync_form_draft_catalog_references();""");
            migrationBuilder.Sql("""CREATE TRIGGER sync_form_active_catalog_references AFTER INSERT OR UPDATE OF "ActiveVersionId" ON tenant."FormDefinitionStates" FOR EACH ROW EXECUTE FUNCTION tenant.sync_form_active_catalog_references();""");

            // El guardado por EF puede usar un savepoint. El padre incorpora los cambios previos al UPDATE,
            // y los posteriores se aplican en el mismo savepoint. Sólo quedan diferidos los que no guardaron el padre.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.merge_form_catalog_field_counts(counts jsonb, changes jsonb) RETURNS jsonb LANGUAGE sql IMMUTABLE AS $function$""" +
                """ SELECT coalesce(jsonb_object_agg(field.key, field.quantity), '{}'::jsonb) FROM (""" +
                """ SELECT delta.key, sum(delta.value::int)::int AS quantity FROM (SELECT * FROM jsonb_each_text(counts) UNION ALL SELECT * FROM jsonb_each_text(changes)) AS delta""" +
                """ GROUP BY delta.key HAVING sum(delta.value::int) <> 0) AS field; $function$;""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.apply_form_catalog_option_counts() RETURNS trigger LANGUAGE plpgsql AS $function$""" +
                """ DECLARE pending jsonb := coalesce(nullif(current_setting('app.form_catalog_option_counts', true), ''), '{}')::jsonb;""" +
                """ DECLARE catalog_key text := NEW."TenantId"::text || ':' || NEW."Id"::text; DECLARE changes jsonb := pending -> catalog_key;""" +
                """ BEGIN IF NOT coalesce(changes ? 'total', false) AND TG_ARGV[0] = 'flush' THEN RETURN NEW; END IF;""" +
                """ IF changes ? 'total' THEN NEW."OptionCount" := NEW."OptionCount" + (changes ->> 'total')::int;""" +
                """ NEW."ActiveOptionCount" := NEW."ActiveOptionCount" + (changes ->> 'active')::int;""" +
                """ NEW."FieldOptionCounts" := tenant.merge_form_catalog_field_counts(NEW."FieldOptionCounts", changes -> 'fields'); END IF;""" +
                """ pending := pending - catalog_key;""" +
                """ IF TG_ARGV[0] = 'save' THEN pending := pending || jsonb_build_object(catalog_key, jsonb_build_object('saved', true)); END IF;""" +
                """ PERFORM set_config('app.form_catalog_option_counts', pending::text, true); RETURN NEW; END; $function$;""");
            migrationBuilder.Sql("""CREATE TRIGGER apply_form_catalog_option_counts_on_save BEFORE INSERT OR UPDATE OF "Name", "Description", "Filters", "IsActive", "Source", "ValueType", "FieldsJson", "Presentation", "ModifiedAtUtc", "ModifiedBy" ON tenant."FormCatalogs" FOR EACH ROW EXECUTE FUNCTION tenant.apply_form_catalog_option_counts('save');""");
            migrationBuilder.Sql("""CREATE TRIGGER apply_form_catalog_option_counts_on_flush BEFORE UPDATE OF "OptionCount" ON tenant."FormCatalogs" FOR EACH ROW EXECUTE FUNCTION tenant.apply_form_catalog_option_counts('flush');""");

            migrationBuilder.Sql("""CREATE FUNCTION tenant.stage_form_catalog_option_counts(scope_id uuid, catalog_id uuid, total_delta integer, active_delta integer, old_values jsonb, new_values jsonb) RETURNS void LANGUAGE plpgsql AS $function$""" +
                """ DECLARE pending jsonb := coalesce(nullif(current_setting('app.form_catalog_option_counts', true), ''), '{}')::jsonb;""" +
                """ DECLARE catalog_key text := scope_id::text || ':' || catalog_id::text; DECLARE changes jsonb := pending -> catalog_key; DECLARE fields_delta jsonb;""" +
                """ BEGIN SELECT coalesce(jsonb_object_agg(field.key, field.quantity), '{}'::jsonb) INTO fields_delta FROM (SELECT delta.key, sum(delta.quantity) AS quantity FROM (""" +
                """ SELECT previous.key, -1 AS quantity FROM jsonb_each_text(CASE WHEN jsonb_typeof(old_values) = 'object' THEN old_values ELSE '{}'::jsonb END) AS previous(key, value) WHERE previous.value <> ''""" +
                """ UNION ALL SELECT next.key, 1 FROM jsonb_each_text(CASE WHEN jsonb_typeof(new_values) = 'object' THEN new_values ELSE '{}'::jsonb END) AS next(key, value) WHERE next.value <> ''""" +
                """ ) AS delta GROUP BY delta.key HAVING sum(delta.quantity) <> 0) AS field;""" +
                """ IF total_delta = 0 AND active_delta = 0 AND fields_delta = '{}'::jsonb THEN RETURN; END IF;""" +
                """ IF changes ? 'saved' THEN""" +
                """ UPDATE tenant."FormCatalogs" SET "OptionCount" = "OptionCount" + total_delta, "ActiveOptionCount" = "ActiveOptionCount" + active_delta,""" +
                """ "FieldOptionCounts" = tenant.merge_form_catalog_field_counts("FieldOptionCounts", fields_delta) WHERE "TenantId" = scope_id AND "Id" = catalog_id;""" +
                """ ELSE changes := jsonb_build_object('total', coalesce((changes ->> 'total')::int, 0) + total_delta, 'active', coalesce((changes ->> 'active')::int, 0) + active_delta,""" +
                """ 'fields', tenant.merge_form_catalog_field_counts(coalesce(changes -> 'fields', '{}'::jsonb), fields_delta));""" +
                """ PERFORM set_config('app.form_catalog_option_counts', (pending || jsonb_build_object(catalog_key, changes))::text, true); END IF; END; $function$;""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.sync_form_catalog_option_counts() RETURNS trigger LANGUAGE plpgsql AS $function$""" +
                """ BEGIN IF TG_OP = 'UPDATE' AND OLD."CatalogId" = NEW."CatalogId" THEN""" +
                """ IF OLD."IsActive" IS DISTINCT FROM NEW."IsActive" OR OLD."FieldValuesJson" IS DISTINCT FROM NEW."FieldValuesJson" THEN""" +
                """ PERFORM tenant.stage_form_catalog_option_counts(NEW."TenantId", NEW."CatalogId", 0, NEW."IsActive"::int - OLD."IsActive"::int, OLD."FieldValuesJson", NEW."FieldValuesJson"); END IF;""" +
                """ ELSE IF TG_OP <> 'INSERT' THEN PERFORM tenant.stage_form_catalog_option_counts(OLD."TenantId", OLD."CatalogId", -1, -OLD."IsActive"::int, OLD."FieldValuesJson", NULL); END IF;""" +
                """ IF TG_OP <> 'DELETE' THEN PERFORM tenant.stage_form_catalog_option_counts(NEW."TenantId", NEW."CatalogId", 1, NEW."IsActive"::int, NULL, NEW."FieldValuesJson"); END IF; END IF;""" +
                """ RETURN NULL; END; $function$;""");
            migrationBuilder.Sql("""CREATE TRIGGER sync_form_catalog_option_counts AFTER INSERT OR UPDATE OF "CatalogId", "IsActive", "FieldValuesJson" OR DELETE ON tenant."FormCatalogItems" FOR EACH ROW EXECUTE FUNCTION tenant.sync_form_catalog_option_counts();""");

            migrationBuilder.Sql("""CREATE FUNCTION tenant.flush_form_catalog_option_counts() RETURNS trigger LANGUAGE plpgsql AS $function$""" +
                """ DECLARE scope_id uuid := coalesce(NEW."TenantId", OLD."TenantId"); DECLARE catalog_id uuid; DECLARE catalog_key text;""" +
                """ BEGIN FOREACH catalog_id IN ARRAY ARRAY[OLD."CatalogId", NEW."CatalogId"] LOOP IF catalog_id IS NOT NULL THEN catalog_key := scope_id::text || ':' || catalog_id::text;""" +
                """ IF coalesce(nullif(current_setting('app.form_catalog_option_counts', true), ''), '{}')::jsonb -> catalog_key ? 'total' THEN""" +
                """ UPDATE tenant."FormCatalogs" SET "OptionCount" = "OptionCount" WHERE "TenantId" = scope_id AND "Id" = catalog_id;""" +
                """ END IF; END IF; END LOOP; RETURN NULL; END; $function$;""");
            migrationBuilder.Sql("""CREATE CONSTRAINT TRIGGER flush_form_catalog_option_counts AFTER INSERT OR UPDATE OF "CatalogId", "IsActive", "FieldValuesJson" OR DELETE ON tenant."FormCatalogItems" DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION tenant.flush_form_catalog_option_counts();""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // Las fuentes se conservan completas. La proyección se puede reconstruir al volver a subir.
            migrationBuilder.Sql("""DROP TRIGGER flush_form_catalog_option_counts ON tenant."FormCatalogItems";""");
            migrationBuilder.Sql("""DROP TRIGGER sync_form_catalog_option_counts ON tenant."FormCatalogItems";""");
            migrationBuilder.Sql("""DROP TRIGGER apply_form_catalog_option_counts_on_flush ON tenant."FormCatalogs";""");
            migrationBuilder.Sql("""DROP TRIGGER apply_form_catalog_option_counts_on_save ON tenant."FormCatalogs";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.flush_form_catalog_option_counts();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.sync_form_catalog_option_counts();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.stage_form_catalog_option_counts(uuid, uuid, integer, integer, jsonb, jsonb);""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.apply_form_catalog_option_counts();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.merge_form_catalog_field_counts(jsonb, jsonb);""");
            migrationBuilder.Sql("""DROP TRIGGER sync_form_active_catalog_references ON tenant."FormDefinitionStates";""");
            migrationBuilder.Sql("""DROP TRIGGER sync_form_draft_catalog_references ON tenant."FormDefinitions";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.sync_form_active_catalog_references();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.sync_form_draft_catalog_references();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.refresh_form_catalog_references(uuid, uuid);""");

            migrationBuilder.DropTable(
                name: "FormCatalogReferences",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "ActiveOptionCount",
                schema: "tenant",
                table: "FormCatalogs");

            migrationBuilder.DropColumn(
                name: "FieldOptionCounts",
                schema: "tenant",
                table: "FormCatalogs");

            migrationBuilder.DropColumn(
                name: "OptionCount",
                schema: "tenant",
                table: "FormCatalogs");
        }
    }
}
