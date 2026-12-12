using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormLocationAccountPrivacy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Las columnas admiten escrituras previas sin atribución. Los índices no bloquean escrituras durante su creación.
            migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
            migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" ADD COLUMN IF NOT EXISTS "LocationAccountId" uuid;""", suppressTransaction: true);
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatMessages" ADD COLUMN IF NOT EXISTS "LocationAccountId" uuid;""", suppressTransaction: true);
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" ADD COLUMN IF NOT EXISTS "LocationAccountId" uuid;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_LocationAccountId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_TenantId_LocationAccountId" ON tenant."FormRecords" ("TenantId", "LocationAccountId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_TenantId_LocationAccountId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChatMessages_TenantId_LocationAccountId" ON tenant."WhatsAppChatMessages" ("TenantId", "LocationAccountId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_TenantId_LocationAccountId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppFlowSessions_TenantId_LocationAccountId" ON tenant."WhatsAppFlowSessions" ("TenantId", "LocationAccountId") WHERE "LocationAccountId" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDefinitions", tenant."FormVersions", tenant."FormRecords", tenant."WhatsAppChatMessages", tenant."WhatsAppFlowSessions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormVersions" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRecords" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChatMessages" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppFlowSessions" NO FORCE ROW LEVEL SECURITY;""");
            // El primer paso atrás conserva la guarda aun si el siguiente paso hacia E19 se ejecuta por separado.
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDefinitions" WHERE "Draft" @? '$.questions[*].recipientFilters[*] ? (@.mode == "answer" || @.mode == "Answer")') OR EXISTS (SELECT 1 FROM tenant."FormVersions" WHERE "Questions" @? '$[*].recipientFilters[*] ? (@.mode == "answer" || @.mode == "Answer")') THEN RAISE EXCEPTION 'Cannot revert with dependent answer filters in a draft or sealed form'; END IF; IF EXISTS (SELECT 1 FROM tenant."FormRecords" WHERE "LocationAccountId" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" WHERE "LocationAccountId" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppFlowSessions" WHERE "LocationAccountId" IS NOT NULL) THEN RAISE EXCEPTION 'Cannot revert while locations are attributed to an account'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormVersions" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."FormRecords" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChatMessages" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppFlowSessions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropColumn(name: "LocationAccountId", schema: "tenant", table: "FormRecords");
            migrationBuilder.DropColumn(name: "LocationAccountId", schema: "tenant", table: "WhatsAppChatMessages");
            migrationBuilder.DropColumn(name: "LocationAccountId", schema: "tenant", table: "WhatsAppFlowSessions");
        }
    }
}
