using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KAN-428. Permite buscar las fallas recientes de Wolverine por fecha sin recorrer el historial.
    /// </summary>
    public partial class DeadLetterHealthIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DROP INDEX CONCURRENTLY IF EXISTS messaging.idx_wolverine_dead_letters_failed_at;",
                suppressTransaction: true);
            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY idx_wolverine_dead_letters_failed_at ON messaging.wolverine_dead_letters USING btree (failed_at) WHERE (failed_at IS NOT NULL);",
                suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DROP INDEX CONCURRENTLY IF EXISTS messaging.idx_wolverine_dead_letters_failed_at;",
                suppressTransaction: true);
        }
    }
}
