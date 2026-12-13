using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class FormRecordSourceDocument : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.AddColumn<Guid>(name: "SourceDocumentId", schema: "tenant", table: "FormRecords", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "SourceRef", schema: "tenant", table: "WhatsAppFlowSessions", type: "uuid", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "SourceAttachmentFieldId", schema: "tenant", table: "WhatsAppFlowSessions", type: "uuid", nullable: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" ADD CONSTRAINT "FK_FormRecords_SourceDocument" FOREIGN KEY ("TenantId", "SourceDocumentId") REFERENCES tenant."FormDocuments" ("TenantId", "Id") ON DELETE RESTRICT NOT VALID;""");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""LOCK TABLE tenant."FormRecords", tenant."WhatsAppFlowSessions" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormRecords" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppFlowSessions" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormRecords" WHERE "SourceDocumentId" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppFlowSessions" WHERE "SourceRef" IS NOT NULL) THEN RAISE EXCEPTION 'A document link cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormRecords" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppFlowSessions" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.DropForeignKey(name: "FK_FormRecords_SourceDocument", schema: "tenant", table: "FormRecords");
        migrationBuilder.DropColumn(name: "SourceDocumentId", schema: "tenant", table: "FormRecords");
        migrationBuilder.DropColumn(name: "SourceAttachmentFieldId", schema: "tenant", table: "WhatsAppFlowSessions");
        migrationBuilder.DropColumn(name: "SourceRef", schema: "tenant", table: "WhatsAppFlowSessions");
    }
}
