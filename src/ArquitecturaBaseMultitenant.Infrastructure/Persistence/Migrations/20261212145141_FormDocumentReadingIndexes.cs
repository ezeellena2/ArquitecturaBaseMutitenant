using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class FormDocumentReadingIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_TenantId_DefinitionId_CompanyId_DuplicateSign~";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormDocuments_TenantId_DefinitionId_CompanyId_DuplicateSign~" ON tenant."FormDocuments" ("TenantId", "DefinitionId", "CompanyId", "DuplicateSignature") WHERE "DuplicateSignature" IS NOT NULL AND "DuplicateOfId" IS NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_TenantId_Sha256_CompanyId_Id";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormDocuments_TenantId_Sha256_CompanyId_Id" ON tenant."FormDocuments" ("TenantId", "Sha256", "CompanyId", "Id") WHERE "Sha256" IS NOT NULL;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_TenantId_DefinitionId_CompanyId_DuplicateSign~";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_TenantId_Sha256_CompanyId_Id";""", suppressTransaction: true);
    }
}
