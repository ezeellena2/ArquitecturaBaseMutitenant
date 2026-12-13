using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0080 (KAN-669): los índices parciales de los archivos del chat que esperan su descarga, por organización y próxima
    /// vez, para el reclamo del turno y el descubrimiento del rescate. Van solos y con CONCURRENTLY, cada creación precedida de
    /// su <c>DROP INDEX CONCURRENTLY IF EXISTS</c> para que un corte sea repetible (como <c>WhatsAppChatIndexes</c>); el modelo
    /// ya los tiene.
    /// </summary>
    public partial class WhatsAppChatFileDueIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatFiles_DueDownloads";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChatFiles_DueDownloads" ON tenant."WhatsAppChatFiles" ("TenantId", "NextAttemptAtUtc") WHERE "State" IN ('Pending', 'Retrying');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_PlatformWhatsAppChatFiles_DueDownloads";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_PlatformWhatsAppChatFiles_DueDownloads" ON platform."PlatformWhatsAppChatFiles" ("NextAttemptAtUtc") WHERE "State" IN ('Pending', 'Retrying');""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatFiles_DueDownloads";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_PlatformWhatsAppChatFiles_DueDownloads";""", suppressTransaction: true);
        }
    }
}
