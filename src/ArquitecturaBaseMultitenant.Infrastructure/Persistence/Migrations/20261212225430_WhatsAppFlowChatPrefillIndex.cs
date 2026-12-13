using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppFlowChatPrefillIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_ChatPrefill";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppFlowSessions_ChatPrefill" ON tenant."WhatsAppFlowSessions" ("TenantId", "ConversationId", "SentAtUtc", "Id") WHERE "State" = 'Pending' AND "ResponseMessageId" IS NULL AND "ReplacedBySessionId" IS NULL AND "LocationState" IS DISTINCT FROM 'Requested';""", suppressTransaction: true);
            migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_ChatPrefill";""", suppressTransaction: true);
            migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
        }
    }
}
