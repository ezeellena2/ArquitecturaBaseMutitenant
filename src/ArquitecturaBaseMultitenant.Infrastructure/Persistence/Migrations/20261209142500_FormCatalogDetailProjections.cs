using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>Proyecciones que permiten listar y leer detalles de catálogos sin expandir documentos JSON.</summary>
    public partial class FormCatalogDetailProjections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AddColumn<Guid?[]>(
                name: "MemberFilterCompanyIds", schema: "tenant", table: "FormCatalogs",
                type: "uuid[]", nullable: false, defaultValueSql: "ARRAY[]::uuid[]");
            migrationBuilder.AddColumn<Guid?[]>(
                name: "MemberFilterRoleIds", schema: "tenant", table: "FormCatalogs",
                type: "uuid[]", nullable: false, defaultValueSql: "ARRAY[]::uuid[]");

            migrationBuilder.CreateTable(
                name: "FormCatalogFieldReferences",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogFieldId = table.Column<Guid>(type: "uuid", nullable: false),
                    ByFilter = table.Column<bool>(type: "boolean", nullable: false),
                    FormId = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestionFieldId = table.Column<Guid>(type: "uuid", nullable: false),
                    IsActiveVersion = table.Column<bool>(type: "boolean", nullable: false),
                    QuestionLabel = table.Column<string>(type: "text", nullable: false),
                    QuestionPosition = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormCatalogFieldReferences", row => new
                    {
                        row.TenantId, row.CatalogId, row.CatalogFieldId, row.ByFilter,
                        row.FormId, row.QuestionFieldId, row.IsActiveVersion,
                    });
                    table.ForeignKey(
                        name: "FK_FormCatalogFieldReferences_FormCatalogReferences",
                        columns: row => new { row.TenantId, row.CatalogId, row.FormId, row.IsActiveVersion },
                        principalSchema: "tenant",
                        principalTable: "FormCatalogReferences",
                        principalColumns: new[] { "TenantId", "CatalogId", "FormId", "IsActiveVersion" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormCatalogFieldReferences_FormVersion",
                schema: "tenant",
                table: "FormCatalogFieldReferences",
                columns: new[] { "TenantId", "CatalogId", "FormId", "IsActiveVersion" });

            migrationBuilder.EnableTenantRls("tenant", "FormCatalogFieldReferences");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, DELETE ON tenant."FormCatalogFieldReferences" TO mt_app;""");

            migrationBuilder.Sql("""CREATE FUNCTION tenant.form_catalog_reference_uuid(candidate text) RETURNS uuid LANGUAGE sql IMMUTABLE STRICT AS $function$""" +
                """ SELECT CASE WHEN btrim(candidate) ~* '^([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}|[0-9a-f]{32})$' THEN btrim(candidate)::uuid END; $function$;""");

            // La referencia principal se reemplaza al editar/publicar el formulario, también con el binario anterior.
            // La FK borra los usos anteriores y el trigger proyecta las preguntas de las referencias nuevas.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.project_form_catalog_field_references() RETURNS trigger LANGUAGE plpgsql AS $function$""" +
                """ BEGIN INSERT INTO tenant."FormCatalogFieldReferences" ("TenantId", "CatalogId", "CatalogFieldId", "FormId", "QuestionFieldId", "IsActiveVersion", "ByFilter", "QuestionLabel", "QuestionPosition")""" +
                """ SELECT DISTINCT r."TenantId", r."CatalogId", ids.catalog_field, r."FormId", ids.question_field, r."IsActiveVersion", usage.by_filter,""" +
                """ coalesce(question.value ->> 'label', ''), CASE WHEN usage.by_filter THEN 0 ELSE question.ordinal::integer END""" +
                """ FROM new_references AS r""" +
                """ INNER JOIN tenant."FormDefinitions" AS d ON d."TenantId" = r."TenantId" AND d."Id" = r."FormId" """ +
                """ LEFT JOIN tenant."FormDefinitionStates" AS s ON r."IsActiveVersion" AND s."TenantId" = r."TenantId" AND s."DefinitionId" = r."FormId" """ +
                """ LEFT JOIN tenant."FormVersions" AS v ON v."TenantId" = s."TenantId" AND v."DefinitionId" = s."DefinitionId" AND v."Id" = s."ActiveVersionId" """ +
                """ CROSS JOIN LATERAL (SELECT CASE WHEN r."IsActiveVersion" THEN v."Questions" ELSE d."Draft" -> 'questions' END AS questions) AS source""" +
                """ CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(source.questions) = 'array' THEN source.questions ELSE '[]'::jsonb END) WITH ORDINALITY AS question(value, ordinal)""" +
                """ CROSS JOIN LATERAL (SELECT question.value -> 'presentation' -> 'title' AS title, question.value -> 'presentation' -> 'description' AS description,""" +
                """ question.value -> 'recipientFilters' AS filters) AS parts""" +
                """ CROSS JOIN LATERAL (""" +
                """ SELECT filter.value ->> 'fieldId' AS field_id, true AS by_filter FROM jsonb_array_elements(CASE WHEN jsonb_typeof(parts.filters) = 'array' THEN parts.filters ELSE '[]'::jsonb END) AS filter(value)""" +
                """ UNION ALL SELECT substring(place.value from 7), false FROM jsonb_array_elements_text(""" +
                """ (CASE WHEN jsonb_typeof(parts.title) = 'array' THEN parts.title ELSE '[]'::jsonb END) ||""" +
                """ (CASE WHEN jsonb_typeof(parts.description) = 'array' THEN parts.description ELSE '[]'::jsonb END)) AS place(value)""" +
                """ WHERE starts_with(place.value, 'field:')) AS usage""" +
                """ CROSS JOIN LATERAL (SELECT tenant.form_catalog_reference_uuid(question.value ->> 'fieldId') AS question_field, tenant.form_catalog_reference_uuid(usage.field_id) AS catalog_field) AS ids""" +
                """ WHERE r."CatalogId" = tenant.form_catalog_reference_uuid(question.value ->> 'catalogId') AND ids.question_field IS NOT NULL""" +
                """ AND ids.catalog_field IS NOT NULL AND (usage.by_filter OR ids.catalog_field <> '00000000-0000-0000-0000-000000000000'::uuid) ON CONFLICT DO NOTHING;""" +
                """ RETURN NULL; END; $function$;""");
            migrationBuilder.Sql("""CREATE TRIGGER project_form_catalog_field_references AFTER INSERT ON tenant."FormCatalogReferences" REFERENCING NEW TABLE AS new_references FOR EACH STATEMENT EXECUTE FUNCTION tenant.project_form_catalog_field_references();""");

            // Un ID inválido se mantiene como NULL en el array: igual que un ID inexistente, hace que el catálogo no sea usable.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.form_catalog_member_filter_ids(filters jsonb, filter_column text) RETURNS uuid[] LANGUAGE sql IMMUTABLE AS $function$""" +
                """ SELECT coalesce(array_agg(DISTINCT tenant.form_catalog_reference_uuid(entry.value)), ARRAY[]::uuid[])""" +
                """ FROM jsonb_array_elements(CASE WHEN jsonb_typeof(filters -> 'conditions') = 'array' THEN filters -> 'conditions' ELSE '[]'::jsonb END) AS condition(value)""" +
                """ CROSS JOIN LATERAL jsonb_array_elements_text(CASE WHEN jsonb_typeof(condition.value -> 'values') = 'array' THEN condition.value -> 'values' ELSE '[]'::jsonb END) AS entry(value)""" +
                """ WHERE condition.value ->> 'column' = filter_column; $function$;""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.project_form_catalog_member_filters() RETURNS trigger LANGUAGE plpgsql AS $function$""" +
                """ BEGIN IF NEW."Source" = 'Members' THEN NEW."MemberFilterRoleIds" := tenant.form_catalog_member_filter_ids(NEW."Filters", 'role');""" +
                """ NEW."MemberFilterCompanyIds" := tenant.form_catalog_member_filter_ids(NEW."Filters", 'company');""" +
                """ ELSE NEW."MemberFilterRoleIds" := ARRAY[]::uuid[]; NEW."MemberFilterCompanyIds" := ARRAY[]::uuid[]; END IF; RETURN NEW; END; $function$;""");
            migrationBuilder.Sql("""CREATE TRIGGER project_form_catalog_member_filters BEFORE INSERT OR UPDATE OF "Filters", "Source" ON tenant."FormCatalogs" FOR EACH ROW EXECUTE FUNCTION tenant.project_form_catalog_member_filters();""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""DROP TRIGGER project_form_catalog_member_filters ON tenant."FormCatalogs";""");
            migrationBuilder.Sql("""DROP TRIGGER project_form_catalog_field_references ON tenant."FormCatalogReferences";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.project_form_catalog_member_filters();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.form_catalog_member_filter_ids(jsonb, text);""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.project_form_catalog_field_references();""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.form_catalog_reference_uuid(text);""");

            migrationBuilder.DropTable(name: "FormCatalogFieldReferences", schema: "tenant");
            migrationBuilder.DropColumn(name: "MemberFilterCompanyIds", schema: "tenant", table: "FormCatalogs");
            migrationBuilder.DropColumn(name: "MemberFilterRoleIds", schema: "tenant", table: "FormCatalogs");
        }
    }
}
