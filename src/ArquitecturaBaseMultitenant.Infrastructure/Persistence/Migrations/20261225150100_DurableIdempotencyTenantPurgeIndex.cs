using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El índice por organización y antigüedad de la purga de vínculos durables, solo y con <c>CONCURRENTLY</c>. Es aditivo:
    /// la versión anterior hace la misma consulta.
    /// </summary>
    public partial class DurableIdempotencyTenantPurgeIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_DurableIdempotencyBindings_TenantId_CreatedAtUtc";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_DurableIdempotencyBindings_TenantId_CreatedAtUtc" ON tenant."DurableIdempotencyBindings" ("TenantId", "CreatedAtUtc", "Id");""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_DurableIdempotencyBindings_TenantId_CreatedAtUtc";""", suppressTransaction: true);
        }
    }
}
