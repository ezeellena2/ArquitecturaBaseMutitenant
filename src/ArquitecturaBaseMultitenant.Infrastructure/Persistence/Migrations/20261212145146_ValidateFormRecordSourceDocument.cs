using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class ValidateFormRecordSourceDocument : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_SourceDocumentId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_FormRecords_TenantId_SourceDocumentId" ON tenant."FormRecords" ("TenantId", "SourceDocumentId") WHERE "SourceDocumentId" IS NOT NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" VALIDATE CONSTRAINT "FK_FormRecords_SourceDocument";""", suppressTransaction: true);
        migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_SourceDocumentId";""", suppressTransaction: true);
    }
}
