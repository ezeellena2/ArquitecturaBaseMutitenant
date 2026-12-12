using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class WhatsAppAttentionIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChats_NeedsPerson";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChats_NeedsPerson" ON tenant."WhatsAppChats" ("TenantId", "Inbox", "LastMessageAtUtc", "Id") WHERE "NeedsPersonAtUtc" IS NOT NULL;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // WhatsAppAssistant conserva el Ã­ndice hasta poder quitar la columna sin perder datos de atenciÃ³n.
    }
}
