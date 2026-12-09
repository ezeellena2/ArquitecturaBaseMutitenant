using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformOutboxValidity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // La versión anterior ignora estas columnas: sus lecturas y actualizaciones conservan las vigencias nuevas.
            // Si la versión anterior inserta la fila única, PostgreSQL completa los cinco valores iniciales.
            migrationBuilder.AddColumn<int>(
                name: "OutboxAccountNoticesAndAlertsHours",
                schema: "platform",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "OutboxBotAutoReplyMinutes",
                schema: "platform",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 15);

            migrationBuilder.AddColumn<int>(
                name: "OutboxBroadcastsHours",
                schema: "platform",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "OutboxChatAndTemplatesHours",
                schema: "platform",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<int>(
                name: "OutboxMandatoryLegalNoticesHours",
                schema: "platform",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 72);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE platform."PlatformSettings" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."PlatformSettings" """
                + """WHERE "OutboxAccountNoticesAndAlertsHours" <> 24 OR "OutboxBotAutoReplyMinutes" <> 15 """
                + """OR "OutboxBroadcastsHours" <> 24 OR "OutboxChatAndTemplatesHours" <> 24 """
                + """OR "OutboxMandatoryLegalNoticesHours" <> 72) THEN """
                + """RAISE EXCEPTION 'The previous schema cannot preserve the configured outbox validity periods.'; END IF; END $$;""");

            migrationBuilder.DropColumn(
                name: "OutboxAccountNoticesAndAlertsHours",
                schema: "platform",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "OutboxBotAutoReplyMinutes",
                schema: "platform",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "OutboxBroadcastsHours",
                schema: "platform",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "OutboxChatAndTemplatesHours",
                schema: "platform",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "OutboxMandatoryLegalNoticesHours",
                schema: "platform",
                table: "PlatformSettings");
        }
    }
}
