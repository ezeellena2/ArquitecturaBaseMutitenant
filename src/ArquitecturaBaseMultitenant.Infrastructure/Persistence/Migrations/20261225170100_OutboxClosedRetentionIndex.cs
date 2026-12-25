using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El índice de la purga sobre la fecha desde la que ahora cuenta el plazo, en su orden. Va solo y con <c>CONCURRENTLY</c>, así
    /// un corte se repite, y con otro nombre; el viejo sale acá mismo, después del <c>CREATE</c>, porque todavía no hay producción:
    /// mientras convivan, la versión anterior recorre la tabla una vez por día.
    /// </summary>
    public partial class OutboxClosedRetentionIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_ClosedRetention";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_ClosedRetention" ON platform."OutboxMessages" (COALESCE("ClosedAtUtc", "SentAtUtc", GREATEST("CreatedAtUtc", "DiscardAfterUtc")), "Id") WHERE ("Status" IN ('Sent', 'Cancelled', 'Uncertain') OR ("Status" = 'Failed' AND "NextAttemptAtUtc" IS NULL)) AND "LeaseId" IS NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Retention";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_Retention";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_OutboxMessages_Retention" ON platform."OutboxMessages" (COALESCE("SentAtUtc", "CreatedAtUtc"), "Id") WHERE ("Status" IN ('Sent', 'Cancelled', 'Uncertain') OR ("Status" = 'Failed' AND "NextAttemptAtUtc" IS NULL)) AND "LeaseId" IS NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_OutboxMessages_ClosedRetention";""", suppressTransaction: true);
        }
    }
}
