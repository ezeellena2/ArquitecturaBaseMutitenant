using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormReading : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<string>(
                name: "Reading",
                schema: "tenant",
                table: "FormVersions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AutoLoad",
                schema: "tenant",
                table: "FormDefinitions",
                type: "boolean",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDefinitions", tenant."FormVersions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormVersions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDefinitions" WHERE "AutoLoad" IS NOT NULL OR "Draft" ? 'reading') OR EXISTS (SELECT 1 FROM tenant."FormVersions" WHERE "Reading" IS NOT NULL) THEN RAISE EXCEPTION 'The form reading configuration has data.'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormVersions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropColumn(
                name: "Reading",
                schema: "tenant",
                table: "FormVersions");

            migrationBuilder.DropColumn(
                name: "AutoLoad",
                schema: "tenant",
                table: "FormDefinitions");
        }
    }
}
