using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class FormSuggestionIndexes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitionStates" VALIDATE CONSTRAINT "FK_FormDefinitionStates_FormSuggestionSets_TenantId_Definition~";""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" VALIDATE CONSTRAINT "FK_FormRecords_FormRecords_TenantId_SuggestedByRecordId";""", suppressTransaction: true);

        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_SuggestedByRecordId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_TenantId_SuggestedByRecordId" ON tenant."FormRecords" ("TenantId", "SuggestedByRecordId") WHERE "SuggestedByRecordId" IS NOT NULL;""", suppressTransaction: true);

        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDefinitionStates_TenantId_DefinitionId_ActiveSuggestion~";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormDefinitionStates_TenantId_DefinitionId_ActiveSuggestion~" ON tenant."FormDefinitionStates" ("TenantId", "DefinitionId", "ActiveSuggestionSetId");""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Los índices sobre las columnas nuevas caen en FormSuggestions sólo después de verificar que no se pierden referencias.
    }
}
