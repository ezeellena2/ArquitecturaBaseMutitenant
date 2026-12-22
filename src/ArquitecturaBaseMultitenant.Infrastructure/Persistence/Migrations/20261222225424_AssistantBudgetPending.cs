using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssistantBudgetPending : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_AssistantBudgetAlerts_Pending";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY IF NOT EXISTS "IX_AssistantBudgetAlerts_Pending" ON platform."AssistantBudgetAlerts" ("Id", "MonthId") WHERE "EnqueuedAtUtc" IS NULL AND "ExpiredAtUtc" IS NULL;""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_AssistantBudgetAlerts_Pending";""", suppressTransaction: true);
        }
    }
}
