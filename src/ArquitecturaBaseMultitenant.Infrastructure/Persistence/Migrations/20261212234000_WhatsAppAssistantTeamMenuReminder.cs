using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class WhatsAppAssistantTeamMenuReminder : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Aditiva y sin excepción a la ADR 0060: la versión anterior no la lee ni la escribe, y un valor que dejó viejo nunca
        // coincide con el menú que se espera, así que solo cuenta el recordatorio del menú actual.
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.AddColumn<Guid>(
            name: "AssistantTeamMenuReminderOutboxId",
            schema: "tenant",
            table: "WhatsAppChats",
            type: "uuid",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Sin el marcador, un chat que ya recibió el recordatorio lo recibe una vez más: nada se pierde.
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.DropColumn(
            name: "AssistantTeamMenuReminderOutboxId",
            schema: "tenant",
            table: "WhatsAppChats");
    }
}
