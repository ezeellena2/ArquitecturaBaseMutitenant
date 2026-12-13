using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public sealed partial class AssistantDocumentWorkResult : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.CreateTable(
            name: "AssistantDocumentWorkResults",
            schema: "tenant",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ProtectedResult = table.Column<byte[]>(type: "bytea", nullable: false),
                ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AssistantDocumentWorkResults", row => new { row.TenantId, row.Id });
                table.ForeignKey(name: "FK_AssistantDocumentWorkResults_Tenants_TenantId", column: row => row.TenantId,
                    principalSchema: "platform", principalTable: "Tenants", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.EnableTenantRls("tenant", "AssistantDocumentWorkResults");
        migrationBuilder.Sql("""GRANT SELECT, INSERT, DELETE ON TABLE tenant."AssistantDocumentWorkResults" TO mt_app;""");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
        migrationBuilder.Sql("""LOCK TABLE tenant."AssistantDocumentWorkResults" IN ACCESS EXCLUSIVE MODE;""");
        migrationBuilder.Sql("""ALTER TABLE tenant."AssistantDocumentWorkResults" NO FORCE ROW LEVEL SECURITY;""");
        migrationBuilder.Sql("SET LOCAL row_security = off;");
        migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."AssistantDocumentWorkResults") THEN RAISE EXCEPTION 'Pending assistant document work results exist.'; END IF; END $$;""");
        migrationBuilder.DropTable(name: "AssistantDocumentWorkResults", schema: "tenant");
    }
}
