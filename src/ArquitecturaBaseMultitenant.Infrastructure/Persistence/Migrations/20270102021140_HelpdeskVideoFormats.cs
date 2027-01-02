using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskVideoFormats : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // Las copias anteriores no mandan el formato. Solo admitían MP4.
            migrationBuilder.AddColumn<string>(
                name: "MediaType",
                schema: "tenant",
                table: "HelpdeskVideoGrants",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "video/mp4");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."HelpdeskVideoGrants" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskVideoGrants" NO FORCE ROW LEVEL SECURITY;""");
            // Un permiso sin terminar perdería su formato. Terminado o usado, el archivo ya es MP4. Vencen solos en un día.
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM tenant."HelpdeskVideoGrants" WHERE "MediaType" <> 'video/mp4' AND NOT "Consumed" AND "CompletedFileId" IS NULL) THEN RAISE EXCEPTION 'Cannot remove the format of pending helpdesk videos'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskVideoGrants" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropColumn(
                name: "MediaType",
                schema: "tenant",
                table: "HelpdeskVideoGrants");
        }
    }
}
