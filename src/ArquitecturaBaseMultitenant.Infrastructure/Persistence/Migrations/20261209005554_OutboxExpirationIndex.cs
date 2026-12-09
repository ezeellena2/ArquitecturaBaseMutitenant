using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-471: índice parcial para descubrir y vencer en bloque las filas del outbox sin lease cuyo <c>DiscardAfterUtc</c>
    /// ya pasó, sin recorrer los avisos vigentes ni el historial terminado. Corre con <c>CONCURRENTLY</c>.
    /// </summary>
    public partial class OutboxExpirationIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Expiration";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Expiration" ON platform."OutboxMessages" ("DiscardAfterUtc", "Id") WHERE "Status" IN ('Pending', 'Failed') AND "NextAttemptAtUtc" IS NOT NULL AND "LeaseId" IS NULL AND "DiscardAfterUtc" IS NOT NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Expiration";""", suppressTransaction: true);
        }
    }
}
