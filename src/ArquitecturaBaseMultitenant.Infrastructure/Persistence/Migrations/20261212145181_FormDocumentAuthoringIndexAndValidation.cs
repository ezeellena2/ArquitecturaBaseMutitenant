using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class FormDocumentAuthoringIndexAndValidation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_TenantId_BuiltDefinitionId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormDocuments_TenantId_BuiltDefinitionId" ON tenant."FormDocuments" ("TenantId", "BuiltDefinitionId") WHERE "BuiltDefinitionId" IS NOT NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormDocuments" VALIDATE CONSTRAINT "FK_FormDocuments_BuiltDefinition";""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_TenantId_BuiltDefinitionId";""", suppressTransaction: true);
    }
}
