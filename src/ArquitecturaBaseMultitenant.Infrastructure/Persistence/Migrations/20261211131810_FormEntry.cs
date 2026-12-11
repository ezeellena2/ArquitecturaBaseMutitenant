using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormEntry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // ADR 0060 y decisión 123: todavía no se desplegó el módulo, así que E20 puede leer y escribir estos campos juntos.
            migrationBuilder.AddColumn<bool>(
                name: "AppOnly",
                schema: "tenant",
                table: "FormVersions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PublishedWithoutNumber",
                schema: "tenant",
                table: "FormVersions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AppOnly",
                schema: "tenant",
                table: "FormDefinitions",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDefinitions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormVersions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormVersions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDefinitions" WHERE "AppOnly") OR EXISTS (SELECT 1 FROM tenant."FormVersions" WHERE "AppOnly" OR "PublishedWithoutNumber") THEN RAISE EXCEPTION 'FormEntry cannot be reverted with forms configured or published in the app'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormVersions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropColumn(
                name: "AppOnly",
                schema: "tenant",
                table: "FormVersions");

            migrationBuilder.DropColumn(
                name: "PublishedWithoutNumber",
                schema: "tenant",
                table: "FormVersions");

            migrationBuilder.DropColumn(
                name: "AppOnly",
                schema: "tenant",
                table: "FormDefinitions");
        }
    }
}
