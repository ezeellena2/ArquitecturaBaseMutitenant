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
        migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_Number";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_FormRecords_TenantId_DefinitionId_Number" ON tenant."FormRecords" ("TenantId", "DefinitionId", "Number");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordFiles_TenantId_FileId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_FormRecordFiles_TenantId_FileId" ON tenant."FormRecordFiles" ("TenantId", "FileId");""", suppressTransaction: true);
        migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
    }
}
