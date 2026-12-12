using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class WhatsAppFormNoticeIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_TenantId_FormActionNoticeId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_WhatsAppChatMessages_TenantId_FormActionNoticeId" ON tenant."WhatsAppChatMessages" ("TenantId", "FormActionNoticeId") WHERE "FormActionNoticeId" IS NOT NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionRecipients_TenantId_OutboxMessageId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormActionRecipients_TenantId_OutboxMessageId" ON tenant."FormActionRecipients" ("TenantId", "OutboxMessageId") WHERE "OutboxMessageId" IS NOT NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionRecipients_TenantId_LocationAccountId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormActionRecipients_TenantId_LocationAccountId" ON tenant."FormActionRecipients" ("TenantId", "LocationAccountId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionRecipients_TenantId_LocationAccountId";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionRecipients_TenantId_OutboxMessageId";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_TenantId_FormActionNoticeId";""", suppressTransaction: true);
    }
}
