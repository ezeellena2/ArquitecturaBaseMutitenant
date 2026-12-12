using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppTemplateHeader : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<string>(
                name: "HeaderFormat",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HeaderFormat",
                schema: "tenant",
                table: "WhatsAppTemplates",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HeaderFormat",
                schema: "platform",
                table: "PlatformWhatsAppTemplates",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // La imagen compatible vuelve sin revertir el esquema. Retirar una columna usada rompería el envío de esa plantilla.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE identity."WhatsAppTemplateStates", tenant."WhatsAppTemplates", platform."PlatformWhatsAppTemplates" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppTemplates" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $rollback$ BEGIN IF EXISTS (SELECT 1 FROM identity."WhatsAppTemplateStates" WHERE "HeaderFormat" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppTemplates" WHERE "HeaderFormat" IS NOT NULL) OR EXISTS (SELECT 1 FROM platform."PlatformWhatsAppTemplates" WHERE "HeaderFormat" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsAppTemplateHeader cannot be reverted with document templates'; END IF; END; $rollback$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppTemplates" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropColumn(
                name: "HeaderFormat",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "HeaderFormat",
                schema: "tenant",
                table: "WhatsAppTemplates");

            migrationBuilder.DropColumn(
                name: "HeaderFormat",
                schema: "platform",
                table: "PlatformWhatsAppTemplates");
        }
    }
}
