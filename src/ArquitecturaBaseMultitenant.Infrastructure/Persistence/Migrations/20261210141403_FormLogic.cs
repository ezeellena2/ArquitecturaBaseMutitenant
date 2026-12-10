using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormLogic : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // ADR 0060: el primer despliegue de E10 parte de este corte, sin binarios E18 en producción.
            // Las columnas son aditivas; el CHECK tolera las escrituras E18, que dejan Currency en null.
            // Calculation/Rows y los datos de lógica se leen y escriben en ese corte. Una imagen anterior a E19
            // no conoce esos tipos ni su visibilidad, así que el Down se niega si ya hay datos que no puede leer.
            migrationBuilder.AddColumn<string>(
                name: "Currency",
                schema: "tenant",
                table: "FormRecordValues",
                type: "character(3)",
                nullable: true);

            migrationBuilder.AddColumn<Guid[]>(
                name: "HiddenFieldIds",
                schema: "tenant",
                table: "FormRecords",
                type: "uuid[]",
                nullable: false,
                defaultValueSql: "ARRAY[]::uuid[]");

            migrationBuilder.AddColumn<bool>(
                name: "ByCalculation",
                schema: "tenant",
                table: "FormCatalogFieldReferences",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "FormRecordRowValues",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    BlockFieldId = table.Column<Guid>(type: "uuid", nullable: false),
                    RowPosition = table.Column<short>(type: "smallint", nullable: false),
                    FieldId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    TextValue = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    NumberValue = table.Column<decimal>(type: "numeric(28,10)", precision: 28, scale: 10, nullable: true),
                    Currency = table.Column<string>(type: "character(3)", nullable: true),
                    DateValue = table.Column<DateOnly>(type: "date", nullable: true),
                    BoolValue = table.Column<bool>(type: "boolean", nullable: true),
                    ChoiceId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChoiceLabel = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    CatalogId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChoiceCode = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ChoiceDetail = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ChoiceValue = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    ChoiceFields = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormRecordRowValues", x => new { x.TenantId, x.RecordId, x.BlockFieldId, x.RowPosition, x.FieldId });
                    table.CheckConstraint("CK_FormRecordRowValues_AllowedType", " \"Type\" IN ('ShortText', 'LongText', 'Number', 'Date', 'YesNo', 'Choice', 'Calculation') ");
                    table.CheckConstraint("CK_FormRecordRowValues_Currency", "(\"Currency\" IS NULL OR (\"Type\" = 'Calculation' AND \"Currency\" ~ '^[A-Z]{3}$')) AND (\"Type\" <> 'Calculation' OR \"NumberValue\" IS NOT NULL)");
                    table.CheckConstraint("CK_FormRecordRowValues_Position", " \"RowPosition\" BETWEEN 0 AND 99 AND \"BlockFieldId\" <> \"FieldId\" ");
                    table.CheckConstraint("CK_FormRecordRowValues_SingleValue", "num_nonnulls(\"TextValue\", \"NumberValue\", \"DateValue\", \"BoolValue\", \"ChoiceId\") = 1 AND (\"NumberValue\" IS NULL OR \"NumberValue\" <> 'NaN') AND ((\"ChoiceId\" IS NOT NULL) = (\"ChoiceLabel\" IS NOT NULL)) AND (\"ChoiceId\" IS NOT NULL OR (\"CatalogId\" IS NULL AND \"ChoiceCode\" IS NULL AND \"ChoiceDetail\" IS NULL AND \"ChoiceValue\" IS NULL AND \"ChoiceFields\" IS NULL))");
                    table.ForeignKey(
                        name: "FK_FormRecordRowValues_FormRecords_TenantId_RecordId",
                        columns: x => new { x.TenantId, x.RecordId },
                        principalSchema: "tenant",
                        principalTable: "FormRecords",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormRecordRowValues_TenantId_CatalogId_ChoiceId",
                schema: "tenant",
                table: "FormRecordRowValues",
                columns: new[] { "TenantId", "CatalogId", "ChoiceId" });

            migrationBuilder.EnableTenantRls("tenant", "FormRecordRowValues");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."FormRecordRowValues" TO mt_app;""");

            // El índice de expresión no es parte del modelo EF; usa la función y el alcance de búsqueda de E15.
            migrationBuilder.Sql("""CREATE INDEX "IX_FormRecordRowValues_Search_TextValue" ON tenant."FormRecordRowValues" USING gin (public.f_unaccent(lower("TextValue")) public.gin_trgm_ops) WHERE "Type" = 'LongText';""");

            // KAN-473 elimina los usos anteriores por FK al regenerar referencias. Calculation no comparte identidad
            // con una pregunta que usa presentación o filtros de catálogo.
            migrationBuilder.Sql(""" CREATE FUNCTION tenant.project_form_catalog_calculation_references() RETURNS trigger LANGUAGE plpgsql AS $function$ """ +
                """ BEGIN """ +
                """ INSERT INTO tenant."FormCatalogFieldReferences" """ +
                """ ("TenantId", "CatalogId", "CatalogFieldId", "FormId", "QuestionFieldId", "IsActiveVersion", """ +
                """ "ByFilter", "ByCalculation", "QuestionLabel", "QuestionPosition") """ +
                """ SELECT DISTINCT r."TenantId", r."CatalogId", ids.catalog_field, r."FormId", ids.question_field, """ +
                """ r."IsActiveVersion", false, true, coalesce(calculation.value ->> 'label', ''), calculation.ordinal::integer """ +
                """ FROM new_references AS r """ +
                """ JOIN tenant."FormDefinitions" AS d ON d."TenantId" = r."TenantId" AND d."Id" = r."FormId" """ +
                """ LEFT JOIN tenant."FormDefinitionStates" AS s ON r."IsActiveVersion" AND s."TenantId" = r."TenantId" AND s."DefinitionId" = r."FormId" """ +
                """ LEFT JOIN tenant."FormVersions" AS v ON v."TenantId" = s."TenantId" AND v."DefinitionId" = s."DefinitionId" AND v."Id" = s."ActiveVersionId" """ +
                """ CROSS JOIN LATERAL ( """ +
                """ SELECT CASE WHEN r."IsActiveVersion" THEN v."Questions" ELSE d."Draft" -> 'questions' END AS questions """ +
                """ ) AS stored """ +
                """ CROSS JOIN LATERAL ( """ +
                """ SELECT CASE WHEN jsonb_typeof(stored.questions) = 'array' THEN stored.questions ELSE '[]'::jsonb END AS questions """ +
                """ ) AS form """ +
                """ CROSS JOIN LATERAL jsonb_array_elements(form.questions) WITH ORDINALITY AS calculation(value, ordinal) """ +
                """ CROSS JOIN LATERAL ( """ +
                """ SELECT calculation.value -> 'calculation' -> 'tokens' AS tokens """ +
                """ ) AS formula """ +
                """ CROSS JOIN LATERAL jsonb_array_elements( """ +
                """ CASE WHEN jsonb_typeof(formula.tokens) = 'array' THEN formula.tokens ELSE '[]'::jsonb END """ +
                """ ) AS token(value) """ +
                """ CROSS JOIN LATERAL jsonb_array_elements(form.questions) AS input(value) """ +
                """ CROSS JOIN LATERAL ( """ +
                """ SELECT tenant.form_catalog_reference_uuid(calculation.value ->> 'fieldId') AS question_field, """ +
                """ tenant.form_catalog_reference_uuid(token.value ->> 'catalogFieldId') AS catalog_field """ +
                """ ) AS ids """ +
                """ WHERE calculation.value ->> 'type' = 'Calculation' AND token.value ->> 'kind' = 'CatalogField' """ +
                """ AND tenant.form_catalog_reference_uuid(input.value ->> 'fieldId') """ +
                """ = tenant.form_catalog_reference_uuid(token.value ->> 'fieldId') """ +
                """ AND tenant.form_catalog_reference_uuid(input.value ->> 'catalogId') = r."CatalogId" """ +
                """ AND ids.question_field IS NOT NULL AND ids.catalog_field IS NOT NULL """ +
                """ ON CONFLICT DO NOTHING; """ +
                """ RETURN NULL; """ +
                """ END; $function$; """);
            migrationBuilder.Sql("""CREATE TRIGGER project_form_catalog_calculation_references AFTER INSERT ON tenant."FormCatalogReferences" REFERENCING NEW TABLE AS new_references FOR EACH STATEMENT EXECUTE FUNCTION tenant.project_form_catalog_calculation_references();""");

            // La siguiente migración valida las filas viejas sin el bloqueo fuerte de este ADD.
            migrationBuilder.Sql(""" ALTER TABLE tenant."FormRecordValues" ADD CONSTRAINT "CK_FormRecordValues_LogicValue" CHECK """ +
                """ (("Currency" IS NULL OR ("Type" = 'Calculation' AND "Currency" ~ '^[A-Z]{3}$')) """ +
                """ AND ("Type" <> 'Calculation' OR "NumberValue" IS NOT NULL) """ +
                """ AND ("Type" <> 'Rows' OR ("NumberValue" IS NOT NULL AND "NumberValue" BETWEEN 1 AND 100 AND "NumberValue" = trunc("NumberValue")))) """ +
                """ NOT VALID; """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // Solo el dueño, bajo bloqueo y con RLS restaurada en la transacción. Una versión retirada puede tener respuestas.
            migrationBuilder.Sql(""" LOCK TABLE tenant."FormDefinitions", tenant."FormVersions", tenant."FormRecords", tenant."FormRecordValues", """ +
                """ tenant."FormRecordRowValues", tenant."FormCatalogFieldReferences" IN ACCESS EXCLUSIVE MODE; """ +
                """ ALTER TABLE tenant."FormDefinitions" NO FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormVersions" NO FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormRecords" NO FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormRecordValues" NO FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormRecordRowValues" NO FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormCatalogFieldReferences" NO FORCE ROW LEVEL SECURITY; """ +
                """ DO $guard$ """ +
                """ BEGIN """ +
                """ IF EXISTS (SELECT 1 FROM tenant."FormRecordRowValues") """ +
                """ OR EXISTS (SELECT 1 FROM tenant."FormRecords" WHERE cardinality("HiddenFieldIds") > 0) """ +
                """ OR EXISTS (SELECT 1 FROM tenant."FormRecordValues" WHERE "Currency" IS NOT NULL OR "Type" IN ('Calculation', 'Rows')) """ +
                """ OR EXISTS ( """ +
                """ SELECT 1 FROM tenant."FormDefinitions" """ +
                """ WHERE "Draft" @? '$.questions[*] ? (@.type == "Calculation" || @.type == "Rows" || exists(@.visibleIf[0]) || @.calculation != null || @.rows != null || @.rowsOf != null)' """ +
                """ ) OR EXISTS ( """ +
                """ SELECT 1 FROM tenant."FormVersions" """ +
                """ WHERE "Questions" @? '$[*] ? (@.type == "Calculation" || @.type == "Rows" || exists(@.visibleIf[0]) || @.calculation != null || @.rows != null || @.rowsOf != null)' """ +
                """ ) OR EXISTS (SELECT 1 FROM tenant."FormCatalogFieldReferences" WHERE "ByCalculation") """ +
                """ THEN """ +
                """ RAISE EXCEPTION 'Form logic definitions or records cannot be represented by the previous release.'; """ +
                """ END IF; """ +
                """ END; $guard$; """ +
                """ ALTER TABLE tenant."FormCatalogFieldReferences" FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormRecordRowValues" FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormRecordValues" FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormRecords" FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormVersions" FORCE ROW LEVEL SECURITY; """ +
                """ ALTER TABLE tenant."FormDefinitions" FORCE ROW LEVEL SECURITY; """);

            migrationBuilder.Sql("""DROP TRIGGER project_form_catalog_calculation_references ON tenant."FormCatalogReferences";""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.project_form_catalog_calculation_references();""");

            migrationBuilder.DropTable(
                name: "FormRecordRowValues",
                schema: "tenant");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FormRecordValues_LogicValue",
                schema: "tenant",
                table: "FormRecordValues");

            migrationBuilder.DropColumn(
                name: "Currency",
                schema: "tenant",
                table: "FormRecordValues");

            migrationBuilder.DropColumn(
                name: "HiddenFieldIds",
                schema: "tenant",
                table: "FormRecords");

            migrationBuilder.DropColumn(
                name: "ByCalculation",
                schema: "tenant",
                table: "FormCatalogFieldReferences");
        }
    }
}
