using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ValidateFormLogic : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
            migrationBuilder.Sql("""ALTER TABLE tenant."FormRecordValues" VALIDATE CONSTRAINT "CK_FormRecordValues_LogicValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // Un borrador E19 ya guardado, o una versión sellada, obtiene sus usos por el mismo trigger que una edición.
            // Recorrer por organización conserva RLS. La función previa de KAN-473 serializa con el guardado por formulario.
            migrationBuilder.Sql(""" DO $backfill$ """ +
                """ DECLARE scope_id uuid; """ +
                """ DECLARE form_id uuid; """ +
                """ BEGIN """ +
                """ FOR scope_id IN SELECT "Id" FROM platform."Tenants" ORDER BY "Id" LOOP """ +
                """ PERFORM set_config('app.tenant_id', scope_id::text, true); """ +
                """ FOR form_id IN """ +
                """ SELECT d."Id" """ +
                """ FROM tenant."FormDefinitions" AS d """ +
                """ LEFT JOIN tenant."FormDefinitionStates" AS s ON s."TenantId" = d."TenantId" AND s."DefinitionId" = d."Id" """ +
                """ LEFT JOIN tenant."FormVersions" AS v ON v."TenantId" = s."TenantId" AND v."DefinitionId" = s."DefinitionId" AND v."Id" = s."ActiveVersionId" """ +
                """ WHERE d."TenantId" = scope_id AND NOT d."IsDeleted" """ +
                """ AND (d."Draft" @? '$.questions[*] ? (@.type == "Calculation")' """ +
                """ OR v."Questions" @? '$[*] ? (@.type == "Calculation")') """ +
                """ ORDER BY d."Id" """ +
                """ LOOP """ +
                """ PERFORM tenant.refresh_form_catalog_references(scope_id, form_id); """ +
                """ END LOOP; """ +
                """ END LOOP; """ +
                """ PERFORM set_config('app.tenant_id', '', true); """ +
                """ END; $backfill$; """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // El CHECK y la proyección se retiran juntos en FormLogic.Down, tras comprobar los datos E19.
        }
    }
}
