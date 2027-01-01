using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformClassificationBudgets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DailyClassificationAmount",
                schema: "platform",
                table: "HelpdeskSettings",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DailyClassificationCurrency",
                schema: "platform",
                table: "HelpdeskSettings",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "MonthlyClassificationAmount",
                schema: "platform",
                table: "HelpdeskSettings",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MonthlyClassificationCurrency",
                schema: "platform",
                table: "HelpdeskSettings",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlatformClassificationOperations",
                schema: "platform",
                columns: table => new
                {
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Model = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    ConnectionVersion = table.Column<long>(type: "bigint", nullable: false),
                    LimitsVersion = table.Column<long>(type: "bigint", nullable: false),
                    TurnId = table.Column<Guid>(type: "uuid", nullable: false),
                    TariffId = table.Column<Guid>(type: "uuid", nullable: false),
                    WindowId = table.Column<Guid>(type: "uuid", nullable: false),
                    DayUtc = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    DailyLimit = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: false),
                    MonthlyLimit = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: false),
                    Maximum = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: false),
                    Claimed = table.Column<bool>(type: "boolean", nullable: false),
                    Released = table.Column<bool>(type: "boolean", nullable: false),
                    Reference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Charge = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformClassificationOperations", x => x.OperationId);
                });

            migrationBuilder.CreateTable(
                name: "PlatformClassificationPeriods",
                schema: "platform",
                columns: table => new
                {
                    StartUtc = table.Column<DateOnly>(type: "date", nullable: false),
                    Monthly = table.Column<bool>(type: "boolean", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Spent = table.Column<decimal>(type: "numeric(29,12)", precision: 29, scale: 12, nullable: false),
                    Held = table.Column<decimal>(type: "numeric(29,12)", precision: 29, scale: 12, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformClassificationPeriods", x => new { x.StartUtc, x.Monthly });
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformClassificationOperations_ActorId_DayUtc",
                schema: "platform",
                table: "PlatformClassificationOperations",
                columns: new[] { "ActorId", "DayUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformClassificationOperations_AttemptId",
                schema: "platform",
                table: "PlatformClassificationOperations",
                column: "AttemptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformClassificationOperations_DayUtc_OperationId",
                schema: "platform",
                table: "PlatformClassificationOperations",
                columns: new[] { "DayUtc", "OperationId" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformClassificationOperations_Reference",
                schema: "platform",
                table: "PlatformClassificationOperations",
                column: "Reference",
                unique: true);

            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE ON TABLE platform."PlatformClassificationOperations", platform."PlatformClassificationPeriods" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT FROM platform."PlatformClassificationOperations")
                        OR EXISTS (SELECT FROM platform."PlatformClassificationPeriods")
                        OR EXISTS (SELECT FROM platform."HelpdeskSettings"
                            WHERE "DailyClassificationAmount" IS NOT NULL OR "DailyClassificationCurrency" IS NOT NULL
                               OR "MonthlyClassificationAmount" IS NOT NULL OR "MonthlyClassificationCurrency" IS NOT NULL)
                    THEN RAISE EXCEPTION 'Cannot remove platform classification budgets or usage'; END IF;
                END $$;
                """);

            migrationBuilder.DropTable(
                name: "PlatformClassificationOperations",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "PlatformClassificationPeriods",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "DailyClassificationAmount",
                schema: "platform",
                table: "HelpdeskSettings");

            migrationBuilder.DropColumn(
                name: "DailyClassificationCurrency",
                schema: "platform",
                table: "HelpdeskSettings");

            migrationBuilder.DropColumn(
                name: "MonthlyClassificationAmount",
                schema: "platform",
                table: "HelpdeskSettings");

            migrationBuilder.DropColumn(
                name: "MonthlyClassificationCurrency",
                schema: "platform",
                table: "HelpdeskSettings");
        }
    }
}
