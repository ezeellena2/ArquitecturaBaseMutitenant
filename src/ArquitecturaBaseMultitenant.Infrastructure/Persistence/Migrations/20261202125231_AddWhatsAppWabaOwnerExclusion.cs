using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-54: garantiza en PostgreSQL que una cuenta de Meta (<c>WabaId</c>) vigente pertenezca a una sola organización
    /// o a Plataforma mediante restricción de exclusión GiST (<c>EX_WhatsAppChannels_WabaId_Owner</c>).
    /// </summary>
    public partial class AddWhatsAppWabaOwnerExclusion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist WITH SCHEMA public;");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM identity."WhatsAppChannels" WHERE "Status" <> 'Disconnected' GROUP BY "WabaId" HAVING COUNT(DISTINCT COALESCE("OrganizationId", '00000000-0000-0000-0000-000000000000'::uuid)) > 1) THEN RAISE EXCEPTION 'Cannot add EX_WhatsAppChannels_WabaId_Owner because an active WabaId is connected to more than one owner.'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE identity."WhatsAppChannels" ADD CONSTRAINT "EX_WhatsAppChannels_WabaId_Owner" EXCLUDE USING gist ("WabaId" WITH =, COALESCE("OrganizationId", '00000000-0000-0000-0000-000000000000'::uuid) WITH <>) WHERE ("Status" <> 'Disconnected');""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""ALTER TABLE identity."WhatsAppChannels" DROP CONSTRAINT IF EXISTS "EX_WhatsAppChannels_WabaId_Owner";""");
        }
    }
}
