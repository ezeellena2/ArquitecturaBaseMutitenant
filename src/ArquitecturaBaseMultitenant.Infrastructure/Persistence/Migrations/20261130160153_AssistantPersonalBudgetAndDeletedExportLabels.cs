using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssistantPersonalBudgetAndDeletedExportLabels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<string>(
                name: "SubjectLabelsJson",
                schema: "platform",
                table: "PlatformAssistantMessages",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyPersonalBudgetAmount",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MonthlyPersonalBudgetCurrency",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubjectLabelsJson",
                schema: "tenant",
                table: "AssistantMessages",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Scope",
                schema: "platform",
                table: "AssistantBudgetMonths",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Business");

            migrationBuilder.AddColumn<string>(
                name: "Scope",
                schema: "platform",
                table: "AssistantBudgetAlerts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Business");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Se niega antes que perder lo que el esquema anterior no representa: los nombres citados que la exportación
            // reemplaza por [Cuenta borrada] (sin ellos, una exportación posterior mostraría el nombre de una cuenta borrada),
            // los meses y avisos del tope Personal (sin Scope pasarían por de una organización y, al volver a subir, el mes
            // Personal siguiente chocaría con el índice único (OrganizationId, Month)) y un tope Personal distinto de USD 50.
            // USD 50 no cuenta: el seed lo escribe en toda instalación nueva y es lo que se lee con la columna vacía. Los
            // mensajes de organización fuerzan la RLS también para su dueño, que corre la migración sin organización: sin
            // NO FORCE la guarda no vería ninguno. Va en la transacción de la migración: si se niega, la RLS sigue forzada.
            migrationBuilder.Sql("""
                LOCK TABLE tenant."AssistantMessages", platform."PlatformAssistantMessages", platform."AssistantBudgetMonths", platform."AssistantBudgetAlerts", platform."AssistantPlatformSettings" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."AssistantMessages" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."AssistantMessages" WHERE "SubjectLabelsJson" IS NOT NULL) OR EXISTS (SELECT 1 FROM platform."PlatformAssistantMessages" WHERE "SubjectLabelsJson" IS NOT NULL) OR EXISTS (SELECT 1 FROM platform."AssistantBudgetMonths" WHERE "Scope" <> 'Business') OR EXISTS (SELECT 1 FROM platform."AssistantBudgetAlerts" WHERE "Scope" <> 'Business') OR EXISTS (SELECT 1 FROM platform."AssistantPlatformSettings" WHERE "MonthlyPersonalBudgetAmount" <> 50 OR "MonthlyPersonalBudgetCurrency" <> 'USD') THEN RAISE EXCEPTION 'Saved subject labels and the personal assistant budget cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."AssistantMessages" FORCE ROW LEVEL SECURITY;
                """);

            migrationBuilder.DropColumn(
                name: "SubjectLabelsJson",
                schema: "platform",
                table: "PlatformAssistantMessages");

            migrationBuilder.DropColumn(
                name: "MonthlyPersonalBudgetAmount",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "MonthlyPersonalBudgetCurrency",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "SubjectLabelsJson",
                schema: "tenant",
                table: "AssistantMessages");

            migrationBuilder.DropColumn(
                name: "Scope",
                schema: "platform",
                table: "AssistantBudgetMonths");

            migrationBuilder.DropColumn(
                name: "Scope",
                schema: "platform",
                table: "AssistantBudgetAlerts");
        }
    }
}
