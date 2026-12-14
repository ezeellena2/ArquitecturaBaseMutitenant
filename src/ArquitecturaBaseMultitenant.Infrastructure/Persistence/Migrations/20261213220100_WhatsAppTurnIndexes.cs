using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0080 (KAN-705 y KAN-706): los índices parciales de las ráfagas, los audios y los avisos que esperan su turno, por
    /// organización y próxima vez, para el reclamo del turno y el descubrimiento del rescate. Van solos y con CONCURRENTLY, cada
    /// creación precedida de su <c>DROP INDEX CONCURRENTLY IF EXISTS</c> para que un corte sea repetible (como
    /// <c>WhatsAppChatFileDueIndexes</c>); el modelo ya los tiene.
    /// </summary>
    public partial class WhatsAppTurnIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChats_DueAssistantBursts";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChats_DueAssistantBursts" ON tenant."WhatsAppChats" ("TenantId", "NextAttemptAtUtc") WHERE "NextAttemptAtUtc" IS NOT NULL AND "AssistantBurstMessageId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_DueTranscriptions";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChatMessages_DueTranscriptions" ON tenant."WhatsAppChatMessages" ("TenantId", "NextAttemptAtUtc") WHERE "NextAttemptAtUtc" IS NOT NULL AND "MediaKind" = 'Audio';""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_DueNoticeCopies";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChatMessages_DueNoticeCopies" ON tenant."WhatsAppChatMessages" ("TenantId", "NextAttemptAtUtc") WHERE "NextAttemptAtUtc" IS NOT NULL AND "FormActionNoticeId" IS NOT NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChats_DueAssistantBursts";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_DueTranscriptions";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_DueNoticeCopies";""", suppressTransaction: true);
        }
    }
}
