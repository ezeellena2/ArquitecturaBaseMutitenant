using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-185: completa la limpieza pospuesta de KAN-113 (ADR 0066 §6).
    /// <list type="bullet">
    /// <item><c>IX_OutboxMessages_OrderingStillToGo</c> reemplaza a <c>IX_OutboxMessages_Ordering</c>: las mismas columnas, sin el
    /// historial fallido definitivo (<c>NextAttemptAtUtc IS NOT NULL</c>), como la búsqueda de lo anterior de un mismo destino en
    /// <c>OutboxDispatchStore</c>. Un índice que ya existe se reemplaza con otro nombre y nunca se borra primero
    /// (docs/guides/migracion.md, punto 3): mientras se construye el nuevo, la búsqueda sigue con el viejo, y si el
    /// <c>CREATE</c> se corta, el viejo queda válido y el reintento suelta el nuevo inválido y lo vuelve a crear. No es único, y
    /// las dos versiones que conviven usan el nuevo: su <c>NOT EXISTS</c> lleva <c>NextAttemptAtUtc IS NOT NULL</c> desde
    /// 8bf60727. Por eso el viejo sale en esta misma migración, recién después del <c>CREATE</c>, como
    /// <c>IX_OutboxMessages_Fairness</c> en <c>OutboxRotationIndex</c>.</item>
    /// <item><c>IX_OutboxMessages_Due</c> sale, ya sin versión que lo lea.</item>
    /// </list>
    /// Corre entera con <c>CONCURRENTLY</c> (<c>suppressTransaction: true</c>), una sentencia por llamada, repetible ante un
    /// corte. El Down vuelve a crear los dos viejos antes de soltar el nuevo.
    /// </summary>
    public partial class DropOutboxDueAndNarrowOrderingIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_OrderingStillToGo";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_OrderingStillToGo" ON platform."OutboxMessages" ("OrderingKey", "CreatedAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed') AND "NextAttemptAtUtc" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Ordering";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Due";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Ordering";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Ordering" ON platform."OutboxMessages" ("OrderingKey", "CreatedAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Due";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Due" ON platform."OutboxMessages" ("Priority", "NextAttemptAtUtc", "Id") WHERE "Status" IN ('Pending', 'Failed');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_OrderingStillToGo";""", suppressTransaction: true);
        }
    }
}
