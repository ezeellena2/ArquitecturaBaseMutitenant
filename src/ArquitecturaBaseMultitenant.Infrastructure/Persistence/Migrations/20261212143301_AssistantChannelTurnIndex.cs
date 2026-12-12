using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class AssistantChannelTurnIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_AssistantTurnWorks_ActiveChannel";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_AssistantTurnWorks_ActiveChannel" ON platform."AssistantTurnWorks" ("ScopeTenantId", "OwnerUserId", "ChannelId", "ChannelConversationId") NULLS NOT DISTINCT WHERE "ChannelId" IS NOT NULL AND ("Status" = 'Pending' OR "Status" = 'Running');""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE platform."AssistantFinancialOperations" VALIDATE CONSTRAINT "CK_AssistantFinancialOperations_ChannelBinding";""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE platform."AssistantTurnWorks" VALIDATE CONSTRAINT "CK_AssistantTurnWorks_ChannelBinding";""", suppressTransaction: true);
        migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // AssistantChannelTurns retira las columnas y el índice juntos, después de la guarda de datos.
    }
}
