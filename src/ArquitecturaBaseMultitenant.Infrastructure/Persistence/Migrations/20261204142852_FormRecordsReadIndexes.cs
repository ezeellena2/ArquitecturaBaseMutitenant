using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Índices de lectura de respuestas y del segundo carril de <c>FormWorkLeases</c> (E15, §Datos), construidos con
    /// <c>CONCURRENTLY</c> (<c>suppressTransaction: true</c>) y una sentencia por llamada para no bloquear lecturas ni escrituras
    /// de las tablas existentes (<c>docs/guides/migracion.md</c>, punto 3). El índice único de <c>FormWorkLeases</c> se reemplaza
    /// creando el nuevo antes de soltar el anterior, y al revés en <c>Down</c>.
    /// </summary>
    public partial class FormRecordsReadIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormWorkLeases_TenantId_UserId_Lane";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_FormWorkLeases_TenantId_UserId_Lane" ON tenant."FormWorkLeases" ("TenantId", "UserId", "Lane");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormWorkLeases_TenantId_UserId";""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_SubmittedAtUtc_Id";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_TenantId_DefinitionId_SubmittedAtUtc_Id" ON tenant."FormRecords" ("TenantId", "DefinitionId", "SubmittedAtUtc", "Id");""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_RespondentUserId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_TenantId_DefinitionId_RespondentUserId" ON tenant."FormRecords" ("TenantId", "DefinitionId", "RespondentUserId");""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_RespondentContactId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_TenantId_DefinitionId_RespondentContactId" ON tenant."FormRecords" ("TenantId", "DefinitionId", "RespondentContactId");""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_RespondentCompanyIds";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecords_RespondentCompanyIds" ON tenant."FormRecords" USING gin ("RespondentCompanyIds");""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_TenantId_FieldId_ChoiceId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecordValues_TenantId_FieldId_ChoiceId" ON tenant."FormRecordValues" ("TenantId", "FieldId", "ChoiceId");""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_TenantId_FieldId_NumberValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecordValues_TenantId_FieldId_NumberValue" ON tenant."FormRecordValues" ("TenantId", "FieldId", "NumberValue");""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_TenantId_FieldId_DateValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecordValues_TenantId_FieldId_DateValue" ON tenant."FormRecordValues" ("TenantId", "FieldId", "DateValue");""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_Search_TextValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecordValues_Search_TextValue" ON tenant."FormRecordValues" USING gin (public.f_unaccent(lower("TextValue")) public.gin_trgm_ops) WHERE "Type" = 'LongText';""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormWorkLeases_TenantId_UserId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_FormWorkLeases_TenantId_UserId" ON tenant."FormWorkLeases" ("TenantId", "UserId");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormWorkLeases_TenantId_UserId_Lane";""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_Search_TextValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_TenantId_FieldId_DateValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_TenantId_FieldId_NumberValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_TenantId_FieldId_ChoiceId";""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_RespondentCompanyIds";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_RespondentContactId";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_RespondentUserId";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_SubmittedAtUtc_Id";""", suppressTransaction: true);
        }
    }
}
