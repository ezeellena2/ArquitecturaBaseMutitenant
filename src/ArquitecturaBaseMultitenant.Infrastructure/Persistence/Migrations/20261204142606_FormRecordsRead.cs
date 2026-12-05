using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Respuestas de formularios, E15 (§Datos de la spec): <c>FormDashboardSettings</c> y <c>FormRecordCatalogFields</c> en <c>tenant</c>
    /// con RLS y <c>GRANT</c> a <c>mt_app</c>, relleno idempotente de <c>FormRecordCatalogFields</c> desde las respuestas ya selladas y
    /// columna <c>Lane</c> (<c>DEFAULT 'Catalogs'</c>) en <c>FormWorkLeases</c>. Los índices sobre tablas existentes van en la migración
    /// concurrente siguiente (<c>FormRecordsReadIndexes</c>). Excepción de ADR 0060: <c>Lane = 'Records'</c> y <c>Kind = 'RecordExport'</c>,
    /// y la clave nueva de la barrera (<c>FormRecordsReadIndexes</c> y <c>FormWorkLeasesDropUserKey</c>), se agregan y se escriben en el
    /// mismo despliegue porque todavía no hay despliegue activo (la E10 va después del bloque, decisión 123). Por lo mismo, el relleno de
    /// <c>FormRecordCatalogFields</c> corre una sola vez: una imagen de la E14 que conviviera con esta no escribiría los campos sellados
    /// de lo que capture, y sin despliegue activo no hay ninguna que conviva. Una imagen anterior no lee
    /// un <c>Kind</c> que no conoce ni encuentra el árbitro de su <c>ON CONFLICT</c>: volver a ella pide antes este <c>Down</c>, que se
    /// niega si queda algo de la E15. Su negativa y la columna <c>Lane</c>, que al soltarse se lleva la clave del carril, van en la
    /// misma transacción: hasta ahí, ningún <c>Down</c> de la E15 toca esa clave.
    /// </summary>
    public partial class FormRecordsRead : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "FormDashboardSettings",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    Settings = table.Column<string>(type: "jsonb", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormDashboardSettings", x => new { x.TenantId, x.UserId, x.DefinitionId });
                    table.ForeignKey(
                        name: "FK_FormDashboardSettings_FormDefinitions_TenantId_DefinitionId",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FormDashboardSettings_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "FormRecordCatalogFields",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
                    FieldId = table.Column<Guid>(type: "uuid", nullable: false),
                    CatalogFieldId = table.Column<Guid>(type: "uuid", nullable: false),
                    Key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    Type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormRecordCatalogFields", x => new { x.TenantId, x.DefinitionId, x.FieldId, x.CatalogFieldId });
                    table.ForeignKey(
                        name: "FK_FormRecordCatalogFields_FormDefinitions_TenantId_Definition~",
                        columns: x => new { x.TenantId, x.DefinitionId },
                        principalSchema: "tenant",
                        principalTable: "FormDefinitions",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_FormRecordCatalogFields_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FormDashboardSettings_TenantId_DefinitionId",
                schema: "tenant",
                table: "FormDashboardSettings",
                columns: new[] { "TenantId", "DefinitionId" });

            migrationBuilder.EnableTenantRls("tenant", "FormDashboardSettings");
            migrationBuilder.EnableTenantRls("tenant", "FormRecordCatalogFields");
            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant.\"FormDashboardSettings\", tenant.\"FormRecordCatalogFields\" TO mt_app;");

            // Rellena los campos sellados de catálogo con las respuestas ya existentes bajo el alcance RLS de cada organización Business,
            // antes de tomar ACCESS EXCLUSIVE sobre FormWorkLeases.
            migrationBuilder.Sql("""DO $backfill$ DECLARE current_tenant_id uuid; DECLARE previous_scope text := current_setting('app.tenant_id', true); BEGIN FOR current_tenant_id IN SELECT "Id" FROM platform."Tenants" WHERE "Kind" = 'Business' LOOP PERFORM set_config('app.tenant_id', current_tenant_id::text, true); INSERT INTO tenant."FormRecordCatalogFields" ("TenantId", "DefinitionId", "FieldId", "CatalogFieldId", "Key", "Name", "Type", "Position") SELECT DISTINCT ON (r."TenantId", r."DefinitionId", v."FieldId", (sealed.elem ->> 'id')::uuid) r."TenantId", r."DefinitionId", v."FieldId", (sealed.elem ->> 'id')::uuid, sealed.elem ->> 'key', sealed.elem ->> 'name', sealed.elem ->> 'type', COALESCE((SELECT (cf.elem ->> 'position')::integer FROM tenant."FormCatalogs" AS c, jsonb_array_elements(c."FieldsJson") AS cf(elem) WHERE c."TenantId" = v."TenantId" AND c."Id" = v."CatalogId" AND jsonb_typeof(c."FieldsJson") = 'array' AND (cf.elem ->> 'id')::uuid = (sealed.elem ->> 'id')::uuid LIMIT 1), (sealed.ord - 1)::integer) FROM tenant."FormRecordValues" AS v JOIN tenant."FormRecords" AS r ON r."TenantId" = v."TenantId" AND r."Id" = v."RecordId" CROSS JOIN LATERAL jsonb_array_elements(v."ChoiceFields") WITH ORDINALITY AS sealed(elem, ord) WHERE r."TenantId" = current_tenant_id AND v."ChoiceFields" IS NOT NULL AND jsonb_typeof(v."ChoiceFields") = 'array' ORDER BY r."TenantId", r."DefinitionId", v."FieldId", (sealed.elem ->> 'id')::uuid, r."SubmittedAtUtc" DESC, r."Id" DESC, v."Position" ASC ON CONFLICT ("TenantId", "DefinitionId", "FieldId", "CatalogFieldId") DO NOTHING; END LOOP; PERFORM set_config('app.tenant_id', coalesce(previous_scope, ''), true); END $backfill$;""");

            migrationBuilder.AddColumn<string>(
                name: "Lane",
                schema: "tenant",
                table: "FormWorkLeases",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "Catalogs");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Si existen ajustes personales guardados o una barrera activa del carril Records, se niega antes de cualquier DDL.
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDashboardSettings", tenant."FormRecordCatalogFields", tenant."FormWorkLeases" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormDashboardSettings" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormWorkLeases" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDashboardSettings") THEN RAISE EXCEPTION 'Form dashboard settings cannot be represented by the previous schema.'; END IF; IF EXISTS (SELECT 1 FROM tenant."FormWorkLeases" WHERE "Lane" <> 'Catalogs' OR "Kind" = 'RecordExport') THEN RAISE EXCEPTION 'A record export work lease cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormWorkLeases" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormDashboardSettings" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "FormDashboardSettings",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "FormRecordCatalogFields",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "Lane",
                schema: "tenant",
                table: "FormWorkLeases");
        }
    }
}
