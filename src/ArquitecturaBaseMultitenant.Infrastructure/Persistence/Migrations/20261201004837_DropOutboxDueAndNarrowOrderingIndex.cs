using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-185: completa la limpieza pospuesta de KAN-113 (ADR 0066 §6). Borra <c>IX_OutboxMessages_Due</c> (ya sin
    /// versión previa que lo lea) y reemplaza <c>IX_OutboxMessages_Ordering</c> por el filtro que excluye el historial
    /// fallido definitivo (<c>NextAttemptAtUtc IS NOT NULL</c>), alineado con <c>OutboxDispatchStore</c>. Corre entero con
    /// <c>CONCURRENTLY</c> (<c>suppressTransaction: true</c>), una sentencia por llamada, repetible ante un corte.
    /// </summary>
    public partial class DropOutboxDueAndNarrowOrderingIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Due";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Ordering";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Ordering" ON platform."OutboxMessages" ("OrderingKey", "CreatedAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed') AND "NextAttemptAtUtc" IS NOT NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Ordering";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Ordering" ON platform."OutboxMessages" ("OrderingKey", "CreatedAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Due";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Due" ON platform."OutboxMessages" ("Priority", "NextAttemptAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed');""", suppressTransaction: true);
        }
    }
}
