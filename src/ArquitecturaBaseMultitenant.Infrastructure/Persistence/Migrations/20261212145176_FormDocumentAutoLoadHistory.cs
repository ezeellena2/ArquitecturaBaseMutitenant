using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>Las últimas confirmaciones manuales de una versión se leen en orden y con tope para habilitar la carga segura.</summary>
public partial class FormDocumentAutoLoadHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_ManualConfirmationHistory";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormDocuments_ManualConfirmationHistory" ON tenant."FormDocuments" ("TenantId", "DefinitionId", "VersionId", "ReviewedAtUtc", "Id") WHERE "State" = 'Confirmed' AND "ReviewedByUserId" IS NOT NULL AND "ReviewedAtUtc" IS NOT NULL;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDocuments_ManualConfirmationHistory";""", suppressTransaction: true);
}
