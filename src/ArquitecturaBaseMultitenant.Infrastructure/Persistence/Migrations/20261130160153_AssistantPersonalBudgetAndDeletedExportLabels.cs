using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssistantPersonalBudgetAndDeletedExportLabels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<string>(
                name: "SubjectLabelsJson",
                schema: "platform",
                table: "PlatformAssistantMessages",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyPersonalBudgetAmount",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MonthlyPersonalBudgetCurrency",
                schema: "platform",
                table: "AssistantPlatformSettings",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SubjectLabelsJson",
                schema: "tenant",
                table: "AssistantMessages",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Scope",
                schema: "platform",
                table: "AssistantBudgetMonths",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Business");

            migrationBuilder.AddColumn<string>(
                name: "Scope",
                schema: "platform",
                table: "AssistantBudgetAlerts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Business");

            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_AssistantBudgetMonths_Personal_Month";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE UNIQUE INDEX CONCURRENTLY "IX_AssistantBudgetMonths_Personal_Month" ON platform."AssistantBudgetMonths" ("Month") WHERE "Scope" = 'Personal';""", suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS platform."IX_AssistantBudgetMonths_Personal_Month";""", suppressTransaction: true);
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropColumn(
                name: "SubjectLabelsJson",
                schema: "platform",
                table: "PlatformAssistantMessages");

            migrationBuilder.DropColumn(
                name: "MonthlyPersonalBudgetAmount",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "MonthlyPersonalBudgetCurrency",
                schema: "platform",
                table: "AssistantPlatformSettings");

            migrationBuilder.DropColumn(
                name: "SubjectLabelsJson",
                schema: "tenant",
                table: "AssistantMessages");

            migrationBuilder.DropColumn(
                name: "Scope",
                schema: "platform",
                table: "AssistantBudgetMonths");

            migrationBuilder.DropColumn(
                name: "Scope",
                schema: "platform",
                table: "AssistantBudgetAlerts");
        }
    }
}
