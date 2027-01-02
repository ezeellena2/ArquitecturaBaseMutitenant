using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormResourceIcons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<string>(
                name: "Icon",
                schema: "tenant",
                table: "FormDefinitions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Icon",
                schema: "tenant",
                table: "FormCatalogs",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // El dueño no tiene organización. Se comprueban ambas tablas bajo los mismos bloqueos antes de quitar datos.
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDefinitions", tenant."FormCatalogs" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormCatalogs" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM tenant."FormDefinitions" WHERE "Icon" IS NOT NULL) OR EXISTS (SELECT FROM tenant."FormCatalogs" WHERE "Icon" IS NOT NULL) THEN RAISE EXCEPTION 'Saved form or catalog icons prevent rollback'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormCatalogs" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropColumn(
                name: "Icon",
                schema: "tenant",
                table: "FormDefinitions");

            migrationBuilder.DropColumn(
                name: "Icon",
                schema: "tenant",
                table: "FormCatalogs");
        }
    }
}
