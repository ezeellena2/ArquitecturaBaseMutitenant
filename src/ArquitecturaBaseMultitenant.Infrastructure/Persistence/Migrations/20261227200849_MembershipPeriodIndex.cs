using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>El índice se crea aparte. Al reintentar se descarta el índice inválido de un intento interrumpido.</summary>
    public partial class MembershipPeriodIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Members_TenantId_PeriodId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_Members_TenantId_PeriodId" ON tenant."Members" ("TenantId", "PeriodId") WHERE "PeriodId" IS NOT NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Members_TenantId_PeriodId";""", suppressTransaction: true);
        }
    }
}
