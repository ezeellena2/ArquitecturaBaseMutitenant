using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// La primera pasada de la cola de entrada de WhatsApp (KAN-63): lo entrante y los ecos se toman antes que los estados de
    /// entrega, y este índice parcial lee en orden solo lo que les queda pendiente, sin recorrer las entregas de una difusión.
    /// Va solo en su migración, con CONCURRENTLY (guía de migración, regla 3): <c>identity.WhatsAppMessages</c> ya existe.
    /// </summary>
    public partial class WhatsAppPendingConversationIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_WhatsAppMessages_PendingConversation";""", suppressTransaction: true);

            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppMessages_PendingConversation" ON identity."WhatsAppMessages" ("NextAttemptAtUtc", "ReceivedAtUtc", "OccurredAtUtc", "Id") WHERE "ProcessedAtUtc" IS NULL AND "NextAttemptAtUtc" IS NOT NULL AND "EventType" IN ('inbound', 'echo');""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_WhatsAppMessages_PendingConversation";""", suppressTransaction: true);
        }
    }
}
