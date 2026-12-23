using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssistantBudgetDeliveries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""ALTER TABLE platform."AssistantBudgetAlerts" ADD COLUMN IF NOT EXISTS "ExpiredAtUtc" timestamp with time zone;""");
            migrationBuilder.CreateTable(
                name: "AssistantBudgetDeliveries",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AlertId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DestinationKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FinalStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssistantBudgetDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssistantBudgetDeliveries_AssistantBudgetAlerts_AlertId",
                        column: x => x.AlertId,
                        principalSchema: "platform",
                        principalTable: "AssistantBudgetAlerts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AssistantBudgetDeliveries_AlertId_DestinationKey",
                schema: "platform",
                table: "AssistantBudgetDeliveries",
                columns: new[] { "AlertId", "DestinationKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AssistantBudgetDeliveries_MessageId",
                schema: "platform",
                table: "AssistantBudgetDeliveries",
                column: "MessageId",
                unique: true);
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE ON TABLE platform."AssistantBudgetDeliveries" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."AssistantBudgetAlerts", platform."AssistantBudgetDeliveries" IN ACCESS EXCLUSIVE MODE; DO $rollback$ BEGIN IF EXISTS (SELECT FROM platform."AssistantBudgetDeliveries") OR EXISTS (SELECT FROM platform."AssistantBudgetAlerts" WHERE "ExpiredAtUtc" IS NOT NULL) THEN RAISE EXCEPTION 'Cannot revert AssistantBudgetDeliveries with recorded deliveries or closures.'; END IF; END $rollback$;""");
            migrationBuilder.DropTable(
                name: "AssistantBudgetDeliveries",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "ExpiredAtUtc",
                schema: "platform",
                table: "AssistantBudgetAlerts");
        }
    }
}
