using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los índices para contar el cupo diario de una organización sin leer todo su historial de destinatarios (trabajo 12): por cuándo tomó cada
    /// uno su lugar y por cuándo salió. Solos y con CONCURRENTLY, cada creación precedida de su <c>DROP INDEX CONCURRENTLY IF EXISTS</c>
    /// para que un corte sea repetible; el modelo ya los tiene. La versión anterior hace la misma cuenta y también los usa.
    /// </summary>
    public partial class WhatsAppBroadcastPlaceIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppBroadcastRecipients_Queued";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppBroadcastRecipients_Queued" ON tenant."WhatsAppBroadcastRecipients" ("TenantId", "QueuedAtUtc") WHERE "QueuedAtUtc" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppBroadcastRecipients_Sent";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppBroadcastRecipients_Sent" ON tenant."WhatsAppBroadcastRecipients" ("TenantId", "SentAtUtc") WHERE "SentAtUtc" IS NOT NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppBroadcastRecipients_Sent";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppBroadcastRecipients_Queued";""", suppressTransaction: true);
        }
    }
}
