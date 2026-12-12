using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class WhatsAppAssistantTeamMenu : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // La versión anterior omite este marcador transitorio y las conversaciones previas siguen sin valor.
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.AddColumn<Guid>(
            name: "AssistantTeamMenuOutboxId",
            schema: "tenant",
            table: "WhatsAppChats",
            type: "uuid",
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.DropColumn(
            name: "AssistantTeamMenuOutboxId",
            schema: "tenant",
            table: "WhatsAppChats");
    }
}
