using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los índices de las ubicaciones por cuenta empiezan por la cuenta: la baja pregunta en qué organizaciones está
    /// (<c>AccountDeletionDiscovery</c>), y adentro de una se buscan las dos columnas por igualdad. Por eso el nuevo les sirve a las
    /// dos versiones que conviven y el anterior sale acá mismo, después del <c>CREATE</c>.
    /// </summary>
    public partial class AccountDeletionDiscoveryIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_LocationAccountId_TenantId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_LocationAccountId_TenantId" ON tenant."FormRecords" ("LocationAccountId", "TenantId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_LocationAccountId";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_LocationAccountId_TenantId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChatMessages_LocationAccountId_TenantId" ON tenant."WhatsAppChatMessages" ("LocationAccountId", "TenantId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_TenantId_LocationAccountId";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_LocationAccountId_TenantId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppFlowSessions_LocationAccountId_TenantId" ON tenant."WhatsAppFlowSessions" ("LocationAccountId", "TenantId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_TenantId_LocationAccountId";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_LocationAccountId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_TenantId_LocationAccountId" ON tenant."FormRecords" ("TenantId", "LocationAccountId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_LocationAccountId_TenantId";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_TenantId_LocationAccountId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChatMessages_TenantId_LocationAccountId" ON tenant."WhatsAppChatMessages" ("TenantId", "LocationAccountId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_LocationAccountId_TenantId";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_TenantId_LocationAccountId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppFlowSessions_TenantId_LocationAccountId" ON tenant."WhatsAppFlowSessions" ("TenantId", "LocationAccountId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_LocationAccountId_TenantId";""", suppressTransaction: true);
        }
    }
}
