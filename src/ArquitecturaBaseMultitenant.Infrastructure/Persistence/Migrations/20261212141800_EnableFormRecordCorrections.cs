using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class EnableFormRecordCorrections : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_Number";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordFiles_TenantId_FileId";""", suppressTransaction: true);
        migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
        migrationBuilder.Sql("""SELECT tenant.assert_form_workflow_can_roll_back();""");
        // Reponer ambas unicidades es atómico. La guarda bloquea las escrituras entre la prueba y la reposición.
        migrationBuilder.CreateIndex(name: "IX_FormRecords_TenantId_DefinitionId_Number", schema: "tenant", table: "FormRecords",
            columns: ["TenantId", "DefinitionId", "Number"], unique: true);
        migrationBuilder.CreateIndex(name: "IX_FormRecordFiles_TenantId_FileId", schema: "tenant", table: "FormRecordFiles",
            columns: ["TenantId", "FileId"], unique: true);
    }
}
