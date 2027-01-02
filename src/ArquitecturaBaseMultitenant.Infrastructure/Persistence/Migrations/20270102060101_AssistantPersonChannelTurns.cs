using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El canal por el que llegó la pregunta de una persona y lo que consultó su respuesta, para volver a autorizarla antes de entregarla (E2).
    /// Nulas para la app y para la versión anterior, que no toma un turno del motor 8.
    /// </summary>
    public partial class AssistantPersonChannelTurns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<string>(
                name: "Channel",
                schema: "platform",
                table: "AssistantTurnWorks",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ChannelReads",
                schema: "tenant",
                table: "AssistantTurns",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."AssistantTurnWorks" IN ACCESS EXCLUSIVE MODE;""");
            // Sin el canal, una pregunta de WhatsApp pasaría por una de la app y se leería con sus permisos.
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM platform."AssistantTurnWorks" WHERE "Channel" IS NOT NULL) THEN RAISE EXCEPTION 'Cannot remove the channel of existing person questions'; END IF; END $$;""");
            migrationBuilder.DropColumn(
                name: "Channel",
                schema: "platform",
                table: "AssistantTurnWorks");

            migrationBuilder.DropColumn(
                name: "ChannelReads",
                schema: "tenant",
                table: "AssistantTurns");
        }
    }
}
