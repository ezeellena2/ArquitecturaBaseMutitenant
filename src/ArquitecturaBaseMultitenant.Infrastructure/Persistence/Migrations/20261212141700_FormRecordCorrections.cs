using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

public partial class FormRecordCorrections : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_CurrentNumber";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_FormRecords_CurrentNumber" ON tenant."FormRecords" ("TenantId", "DefinitionId", "Number") WHERE "SupersededAtUtc" IS NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_State_Id";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_TenantId_DefinitionId_State_Id" ON tenant."FormRecords" ("TenantId", "DefinitionId", "State", "Id") WHERE "SupersededAtUtc" IS NULL;""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordFiles_TenantId_FileId_RecordId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecordFiles_TenantId_FileId_RecordId" ON tenant."FormRecordFiles" ("TenantId", "FileId", "RecordId");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_CorrectionOfRecordId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_TenantId_CorrectionOfRecordId" ON tenant."FormRecords" ("TenantId", "CorrectionOfRecordId");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_RuleSetId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_TenantId_DefinitionId_RuleSetId" ON tenant."FormRecords" ("TenantId", "DefinitionId", "RuleSetId");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDefinitionStates_TenantId_DefinitionId_ActivePdfDesignId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormDefinitionStates_TenantId_DefinitionId_ActivePdfDesignId" ON tenant."FormDefinitionStates" ("TenantId", "DefinitionId", "ActivePdfDesignId");""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDefinitionStates_TenantId_DefinitionId_ActiveRuleSetId";""", suppressTransaction: true);
        migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormDefinitionStates_TenantId_DefinitionId_ActiveRuleSetId" ON tenant."FormDefinitionStates" ("TenantId", "DefinitionId", "ActiveRuleSetId");""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitionStates" VALIDATE CONSTRAINT "FK_FormDefinitionStates_FormPdfDesigns_TenantId_DefinitionId_A~";""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitionStates" VALIDATE CONSTRAINT "FK_FormDefinitionStates_FormRuleSets_TenantId_DefinitionId_Act~";""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" VALIDATE CONSTRAINT "FK_FormRecords_FormRecords_TenantId_CorrectionOfRecordId";""", suppressTransaction: true);
        migrationBuilder.Sql("""ALTER TABLE tenant."FormRecords" VALIDATE CONSTRAINT "FK_FormRecords_FormRuleSets_TenantId_DefinitionId_RuleSetId";""", suppressTransaction: true);
        migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDefinitionStates_TenantId_DefinitionId_ActiveRuleSetId";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormDefinitionStates_TenantId_DefinitionId_ActivePdfDesignId";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_RuleSetId";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_CorrectionOfRecordId";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordFiles_TenantId_FileId_RecordId";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_State_Id";""", suppressTransaction: true);
        migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_CurrentNumber";""", suppressTransaction: true);
        migrationBuilder.Sql("""RESET lock_timeout;""", suppressTransaction: true);
    }
}
