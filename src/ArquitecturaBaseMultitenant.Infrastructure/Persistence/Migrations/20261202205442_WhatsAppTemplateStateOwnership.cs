using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppTemplateStateOwnership : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<bool>(
                name: "IsUnowned",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PendingDeletion",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // Se niega antes que perder las marcas de estados ajenos o pendientes de borrado: sin ellas, un huérfano en Meta
            // pasaría por propio y aprobable, o quedaría sin reintentar su eliminación (KAN-306).
            migrationBuilder.Sql("""
                LOCK TABLE identity."WhatsAppTemplateStates" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM identity."WhatsAppTemplateStates" WHERE "IsUnowned" OR "PendingDeletion") THEN RAISE EXCEPTION 'Unowned or pending-deletion WhatsApp template states cannot be represented by the previous schema.'; END IF; END $$;
                """);

            migrationBuilder.DropColumn(
                name: "IsUnowned",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "PendingDeletion",
                schema: "identity",
                table: "WhatsAppTemplateStates");
        }
    }
}
