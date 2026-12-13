using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class FormDocumentDiscardOrigin : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // El estado previo es una adición. Reabrir también sabe leer un descarte que aún no lo grabó.
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.AddColumn<string>(name: "StateBeforeDiscard", schema: "tenant", table: "FormDocuments",
            type: "character varying(20)", maxLength: 20, nullable: true);
        // ADR 0060: el bloque aún se despliega en una sola versión; volver atrás perdería el veto de la persona que la pasó.
        migrationBuilder.AddColumn<Guid>(name: "ReviewedByUserId", schema: "tenant", table: "FormDocuments",
            type: "uuid", nullable: true);
        migrationBuilder.AddColumn<DateTime>(name: "ReviewedAtUtc", schema: "tenant", table: "FormDocuments",
            type: "timestamp with time zone", nullable: true);
        migrationBuilder.AddColumn<Guid>(name: "PassedByUserId", schema: "tenant", table: "FormApprovalTasks",
            type: "uuid", nullable: true);

        migrationBuilder.CreateTable("FormDocumentCorrections", schema: "tenant", columns: table => new
        {
            TenantId = table.Column<Guid>(type: "uuid", nullable: false),
            Id = table.Column<Guid>(type: "uuid", nullable: false),
            DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
            DefinitionId = table.Column<Guid>(type: "uuid", nullable: false),
            FieldId = table.Column<Guid>(type: "uuid", nullable: false),
            Proposed = table.Column<byte[]>(type: "bytea", nullable: true),
            Confirmed = table.Column<byte[]>(type: "bytea", nullable: true),
            CorrectedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
            CorrectedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
        }, constraints: table =>
        {
            table.PrimaryKey("PK_FormDocumentCorrections", row => new { row.TenantId, row.Id });
            table.ForeignKey("FK_FormDocumentCorrections_FormDocuments_TenantId_DocumentId",
                row => new { row.TenantId, row.DocumentId }, "FormDocuments",
                principalColumns: new[] { "TenantId", "Id" }, principalSchema: "tenant", onDelete: ReferentialAction.Cascade);
            table.CheckConstraint("CK_FormDocumentCorrections_ValuePair", "\"Proposed\" IS NOT NULL OR \"Confirmed\" IS NOT NULL");
        });
        migrationBuilder.CreateIndex("IX_FormDocumentCorrections_TenantId_DocumentId", schema: "tenant",
            table: "FormDocumentCorrections", columns: new[] { "TenantId", "DocumentId" });
        migrationBuilder.CreateIndex("IX_FormDocCorrections_DefinitionDate", schema: "tenant",
            table: "FormDocumentCorrections", columns: new[] { "TenantId", "DefinitionId", "CorrectedAtUtc", "Id" });
        migrationBuilder.EnableTenantRls("tenant", "FormDocumentCorrections");
        migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant.\"FormDocumentCorrections\" TO mt_app;");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""LOCK TABLE tenant."FormDocuments" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormDocuments" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDocuments" WHERE "StateBeforeDiscard" IS NOT NULL OR "ReviewedByUserId" IS NOT NULL OR "ReviewedAtUtc" IS NOT NULL) THEN RAISE EXCEPTION 'Form documents contain review or discard history that cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."FormDocuments" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""LOCK TABLE tenant."FormApprovalTasks" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormApprovalTasks" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormApprovalTasks" WHERE "PassedByUserId" IS NOT NULL) THEN RAISE EXCEPTION 'Form approvals identify a person who passed a document and cannot be rolled back.'; END IF; END $$; ALTER TABLE tenant."FormApprovalTasks" FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("""LOCK TABLE tenant."FormDocumentCorrections" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."FormDocumentCorrections" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDocumentCorrections") THEN RAISE EXCEPTION 'Form document corrections cannot be represented by the previous schema.'; END IF; END $$;""");
        migrationBuilder.DropTable("FormDocumentCorrections", schema: "tenant");
        migrationBuilder.DropColumn(name: "PassedByUserId", schema: "tenant", table: "FormApprovalTasks");
        migrationBuilder.DropColumn(name: "ReviewedAtUtc", schema: "tenant", table: "FormDocuments");
        migrationBuilder.DropColumn(name: "ReviewedByUserId", schema: "tenant", table: "FormDocuments");
        migrationBuilder.DropColumn(name: "StateBeforeDiscard", schema: "tenant", table: "FormDocuments");
    }
}
