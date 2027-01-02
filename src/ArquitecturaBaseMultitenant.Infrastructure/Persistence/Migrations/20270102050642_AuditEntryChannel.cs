using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AuditEntryChannel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Sin valor por defecto: lo anterior y lo que guarde la versión que convive quedan sin canal.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<string>(
                name: "Channel",
                schema: "tenant",
                table: "AuditEntries",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."AuditEntries" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AuditEntries" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM tenant."AuditEntries" WHERE "Channel" IS NOT NULL) THEN RAISE EXCEPTION 'Cannot remove the audit channel'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AuditEntries" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropColumn(
                name: "Channel",
                schema: "tenant",
                table: "AuditEntries");
        }
    }
}
