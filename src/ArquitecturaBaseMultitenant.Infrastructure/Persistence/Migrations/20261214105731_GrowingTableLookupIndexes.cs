using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Dos búsquedas de listados que con volumen recorrían toda la tabla (KAN-852): el último ingreso de cada cuenta, que ordena
    /// por fecha y Id, y los destinatarios de una ejecución, que no tenían un índice sin filtro por ejecución. Solos y con
    /// CONCURRENTLY, cada creación precedida de su <c>DROP INDEX CONCURRENTLY IF EXISTS</c> para que un corte sea repetible.
    /// El índice nuevo de <c>LoginAudits</c> va con otro nombre y el viejo sale acá mismo, después del <c>CREATE</c>: no era
    /// único y el nuevo empieza por sus mismas columnas, así que sirve también a la versión que convive.
    /// </summary>
    public partial class GrowingTableLookupIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_LoginAudits_UserId_OccurredAtUtc_Id";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_LoginAudits_UserId_OccurredAtUtc_Id" ON identity."LoginAudits" ("UserId", "OccurredAtUtc", "Id");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_LoginAudits_UserId_OccurredAtUtc";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionRecipients_TenantId_ExecutionId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_FormActionRecipients_TenantId_ExecutionId" ON tenant."FormActionRecipients" ("TenantId", "ExecutionId");""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_LoginAudits_UserId_OccurredAtUtc";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_LoginAudits_UserId_OccurredAtUtc" ON identity."LoginAudits" ("UserId", "OccurredAtUtc");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_LoginAudits_UserId_OccurredAtUtc_Id";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_FormActionRecipients_TenantId_ExecutionId";""", suppressTransaction: true);
        }
    }
}
