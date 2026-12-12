using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Índices de lectura de las preguntas del bloque (revisión de la E19): los filtros, conteos y opciones de una pregunta de
    /// un ítem buscan <c>FormRecordRowValues</c> por pregunta y valor, como <c>FormRecordsReadIndexes</c> hizo con
    /// <c>FormRecordValues</c>. Sin ellos, cada consulta recorre todos los ítems de la organización. Se construyen con
    /// <c>CONCURRENTLY</c> (<c>suppressTransaction: true</c>), una sentencia por llamada y soltando antes uno inválido de un
    /// reintento, para no bloquear lecturas ni escrituras (<c>docs/guides/migracion.md</c>). Solo agrega índices: la versión
    /// anterior de la Api convive con ellos, y el <c>Down</c> no pierde datos.
    /// </summary>
    public partial class FormRecordRowValuesReadIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordRowValues_TenantId_FieldId_ChoiceId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecordRowValues_TenantId_FieldId_ChoiceId" ON tenant."FormRecordRowValues" ("TenantId", "FieldId", "ChoiceId");""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordRowValues_TenantId_FieldId_NumberValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecordRowValues_TenantId_FieldId_NumberValue" ON tenant."FormRecordRowValues" ("TenantId", "FieldId", "NumberValue");""", suppressTransaction: true);

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordRowValues_TenantId_FieldId_DateValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormRecordRowValues_TenantId_FieldId_DateValue" ON tenant."FormRecordRowValues" ("TenantId", "FieldId", "DateValue");""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordRowValues_TenantId_FieldId_DateValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordRowValues_TenantId_FieldId_NumberValue";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormRecordRowValues_TenantId_FieldId_ChoiceId";""", suppressTransaction: true);
        }
    }
}
