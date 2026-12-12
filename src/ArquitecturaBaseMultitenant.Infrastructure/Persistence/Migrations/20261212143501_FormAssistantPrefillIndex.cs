using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class FormAssistantPrefillIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_RetainedPrefill";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppFlowSessions_RetainedPrefill" ON tenant."WhatsAppFlowSessions" ("TenantId", "SentAtUtc", "Id") WHERE "ProtectedPrefill" IS NOT NULL;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // FormAssistant quita la columna y el índice después de confirmar que no pierde prefills.
    }
}
