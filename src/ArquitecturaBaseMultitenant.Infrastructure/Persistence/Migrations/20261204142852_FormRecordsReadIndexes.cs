using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Índices de lectura de respuestas y la clave del carril de <c>FormWorkLeases</c>, <c>(TenantId, UserId, Lane)</c> (E15,
    /// §Datos), construidos con <c>CONCURRENTLY</c> (<c>suppressTransaction: true</c>) y una sentencia por llamada para no bloquear
    /// lecturas ni escrituras de las tablas existentes (<c>docs/guides/migracion.md</c>, punto 3). La clave del carril entra con su
    /// propio nombre y la vieja, <c>(TenantId, UserId)</c>, sigue puesta: la suelta <c>FormWorkLeasesDropUserKey</c>, la migración
    /// siguiente, recién con esta anotada. Así un reintento de este <c>Up</c> (un corte antes de anotarlo) suelta y vuelve a armar
    /// la del carril, también si quedó inválida, con la vieja en su lugar, y ningún reintento posterior la toca.
    /// <para>
    /// <c>Down</c> suelta solo los índices de lectura. La clave del carril se va con la columna <c>Lane</c> en
    /// <c>FormRecordsRead.Down</c>, en la misma transacción que su <c>LOCK … ACCESS EXCLUSIVE</c> y su negativa: si durante la
    /// vuelta atrás entra una barrera <c>Records</c>, esa negativa la encuentra con la clave del carril en su lugar, y la Api
    /// conserva el árbitro de su <c>ON CONFLICT ("TenantId", "UserId", "Lane")</c>.
    /// </para>
    /// </summary>
    public partial class FormRecordsReadIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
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

            // La clave del carril, con su nombre y con la vieja todavía puesta: soltarla en un reintento no deja a la barrera sin
            // índice único.
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormWorkLeases_TenantId_UserId_Lane";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_FormWorkLeases_TenantId_UserId_Lane" ON tenant."FormWorkLeases" ("TenantId", "UserId", "Lane");""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_Search_TextValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_TenantId_FieldId_DateValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_TenantId_FieldId_NumberValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordValues_TenantId_FieldId_ChoiceId";""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_RespondentCompanyIds";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_RespondentContactId";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_RespondentUserId";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecords_TenantId_DefinitionId_SubmittedAtUtc_Id";""", suppressTransaction: true);

            // La clave del carril queda: se va con la columna Lane en FormRecordsRead.Down, después de su negativa.
        }
    }
}
