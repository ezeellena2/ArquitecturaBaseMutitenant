using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormCatalogItemValueType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Excepción a la migración sin bloqueos (KAN-33): agrega y exige el tipo en el mismo despliegue sobre tablas de tres
            // días, sin producción, con las dos tablas tomadas primero (catálogo y después opciones, el orden de la aplicación) para
            // que soltar la FK no se cruce con una edición. La versión anterior convive por el backfill y el trigger de abajo.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s'; LOCK TABLE tenant."FormCatalogs", tenant."FormCatalogItems" IN ACCESS EXCLUSIVE MODE;""");

            migrationBuilder.DropForeignKey(
                name: "FK_FormCatalogItems_FormCatalogs_TenantId_CatalogId",
                schema: "tenant",
                table: "FormCatalogItems");

            migrationBuilder.DropIndex(
                name: "IX_FormCatalogItems_TenantId_CatalogId",
                schema: "tenant",
                table: "FormCatalogItems");

            migrationBuilder.AddColumn<string>(
                name: "ValueType",
                schema: "tenant",
                table: "FormCatalogItems",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            // Completa las filas previas y deja el trigger de inserción para convivir con la versión anterior (ADR 0060).
            migrationBuilder.Sql("""LOCK TABLE tenant."FormCatalogs", tenant."FormCatalogItems" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormCatalogs" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormCatalogItems" NO FORCE ROW LEVEL SECURITY; UPDATE tenant."FormCatalogItems" AS item SET "ValueType" = catalog."ValueType" FROM tenant."FormCatalogs" AS catalog WHERE catalog."TenantId" = item."TenantId" AND catalog."Id" = item."CatalogId" AND item."ValueType" IS NULL; ALTER TABLE tenant."FormCatalogs" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormCatalogItems" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.AlterColumn<string>(
                name: "ValueType",
                schema: "tenant",
                table: "FormCatalogItems",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(60)",
                oldMaxLength: 60,
                oldNullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_FormCatalogs_TenantId_Id_ValueType",
                schema: "tenant",
                table: "FormCatalogs",
                columns: new[] { "TenantId", "Id", "ValueType" });

            migrationBuilder.CreateIndex(
                name: "IX_FormCatalogItems_TenantId_CatalogId_ValueType",
                schema: "tenant",
                table: "FormCatalogItems",
                columns: new[] { "TenantId", "CatalogId", "ValueType" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_FormCatalogItems_ValueType_Value",
                schema: "tenant",
                table: "FormCatalogItems",
                sql: "(\"ValueType\" = 'Text' AND \"NumberValue\" IS NULL AND \"DateValue\" IS NULL) OR (\"ValueType\" = 'WholeNumber' AND \"NumberValue\" IS NOT NULL AND \"NumberValue\" <> 'NaN' AND \"NumberValue\" = trunc(\"NumberValue\") AND \"DateValue\" IS NULL) OR (\"ValueType\" = 'DecimalNumber' AND \"NumberValue\" IS NOT NULL AND \"NumberValue\" <> 'NaN' AND \"DateValue\" IS NULL) OR (\"ValueType\" = 'Date' AND \"NumberValue\" IS NULL AND \"DateValue\" IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_FormCatalogItems_FormCatalogs_TenantId_CatalogId_ValueType",
                schema: "tenant",
                table: "FormCatalogItems",
                columns: new[] { "TenantId", "CatalogId", "ValueType" },
                principalSchema: "tenant",
                principalTable: "FormCatalogs",
                principalColumns: new[] { "TenantId", "Id", "ValueType" },
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.fill_form_catalog_item_value_type() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog AS $function$ BEGIN IF NEW."ValueType" IS NULL THEN SELECT catalog."ValueType" INTO NEW."ValueType" FROM tenant."FormCatalogs" AS catalog WHERE catalog."TenantId" = NEW."TenantId" AND catalog."Id" = NEW."CatalogId"; END IF; RETURN NEW; END $function$; REVOKE ALL ON FUNCTION tenant.fill_form_catalog_item_value_type() FROM PUBLIC; CREATE TRIGGER fill_form_catalog_item_value_type BEFORE INSERT ON tenant."FormCatalogItems" FOR EACH ROW EXECUTE FUNCTION tenant.fill_form_catalog_item_value_type();""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP TRIGGER IF EXISTS fill_form_catalog_item_value_type ON tenant."FormCatalogItems"; DROP FUNCTION IF EXISTS tenant.fill_form_catalog_item_value_type();""");

            migrationBuilder.DropForeignKey(
                name: "FK_FormCatalogItems_FormCatalogs_TenantId_CatalogId_ValueType",
                schema: "tenant",
                table: "FormCatalogItems");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_FormCatalogs_TenantId_Id_ValueType",
                schema: "tenant",
                table: "FormCatalogs");

            migrationBuilder.DropIndex(
                name: "IX_FormCatalogItems_TenantId_CatalogId_ValueType",
                schema: "tenant",
                table: "FormCatalogItems");

            migrationBuilder.DropCheckConstraint(
                name: "CK_FormCatalogItems_ValueType_Value",
                schema: "tenant",
                table: "FormCatalogItems");

            migrationBuilder.DropColumn(
                name: "ValueType",
                schema: "tenant",
                table: "FormCatalogItems");

            migrationBuilder.CreateIndex(
                name: "IX_FormCatalogItems_TenantId_CatalogId",
                schema: "tenant",
                table: "FormCatalogItems",
                columns: new[] { "TenantId", "CatalogId" });

            migrationBuilder.AddForeignKey(
                name: "FK_FormCatalogItems_FormCatalogs_TenantId_CatalogId",
                schema: "tenant",
                table: "FormCatalogItems",
                columns: new[] { "TenantId", "CatalogId" },
                principalSchema: "tenant",
                principalTable: "FormCatalogs",
                principalColumns: new[] { "TenantId", "Id" },
                onDelete: ReferentialAction.Cascade);
        }
    }
}
