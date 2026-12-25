using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El índice de la limpieza de avisos leídos suma el Id, el desempate de sus lotes. Va con otro nombre y el viejo sale después
    /// del <c>CREATE</c>: la versión anterior lo consulta por las mismas columnas iniciales, así que el nuevo le sirve igual.
    /// </summary>
    public partial class NotificationReadCleanupIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_NotificationReads_ReadAtUtc_Id";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_NotificationReads_ReadAtUtc_Id" ON identity."NotificationReads" ("ReadAtUtc", "Id");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_NotificationReads_ReadAtUtc";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_NotificationReads_ReadAtUtc";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_NotificationReads_ReadAtUtc" ON identity."NotificationReads" ("ReadAtUtc");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_NotificationReads_ReadAtUtc_Id";""", suppressTransaction: true);
        }
    }
}
