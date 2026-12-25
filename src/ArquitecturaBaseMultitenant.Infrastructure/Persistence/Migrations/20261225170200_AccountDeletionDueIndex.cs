using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El índice con el que cada hora se busca una baja vencida, solo con las cuentas que la tienen programada: una eliminada
    /// conserva su fecha, y sin el filtro la búsqueda las recorría a todas. Va solo, con <c>CONCURRENTLY</c> y con otro nombre; el
    /// viejo sale después del <c>CREATE</c>. Sirve igual a la versión anterior, que hace la misma consulta.
    /// </summary>
    public partial class AccountDeletionDueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_AspNetUsers_DeletionDue";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AspNetUsers_DeletionDue" ON identity."AspNetUsers" ("DeletionScheduledForUtc", "Id") WHERE "Status" IN ('PendingDeletion', 'Suspended') AND "DeletionScheduledForUtc" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_AspNetUsers_DeletionScheduledForUtc";""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_AspNetUsers_DeletionScheduledForUtc";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AspNetUsers_DeletionScheduledForUtc" ON identity."AspNetUsers" ("DeletionScheduledForUtc");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS identity."IX_AspNetUsers_DeletionDue";""", suppressTransaction: true);
        }
    }
}
