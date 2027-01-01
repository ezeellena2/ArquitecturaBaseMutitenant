using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformClassificationOffers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "OpenRouterConnections",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProtectedKey = table.Column<string>(type: "text", nullable: false),
                    ChangedBy = table.Column<Guid>(type: "uuid", nullable: false),
                    ChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastTestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastTestSucceeded = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OpenRouterConnections", x => x.Id);
                    table.CheckConstraint("CK_OpenRouterConnections_Singleton", "\"Id\" = '00000000-0000-0000-0000-000000000022'");
                });

            migrationBuilder.CreateTable(
                name: "PlatformClassificationOffers",
                schema: "platform",
                columns: table => new
                {
                    OperationId = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: false),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uuid", nullable: false),
                    OperatorId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceChannel = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CredentialVersion = table.Column<long>(type: "bigint", nullable: false),
                    SettingsVersion = table.Column<long>(type: "bigint", nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    Daily = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: false),
                    Monthly = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: false),
                    TariffId = table.Column<Guid>(type: "uuid", nullable: false),
                    Model = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Provider = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    MaxTokens = table.Column<int>(type: "integer", nullable: false),
                    Ceiling = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: false),
                    FromUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UntilUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TurnId = table.Column<Guid>(type: "uuid", nullable: false),
                    WindowId = table.Column<Guid>(type: "uuid", nullable: false),
                    DayUtc = table.Column<DateOnly>(type: "date", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Authorized = table.Column<bool>(type: "boolean", nullable: false),
                    CanReconcile = table.Column<bool>(type: "boolean", nullable: false),
                    Reference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Confirmed = table.Column<decimal>(type: "numeric(24,12)", precision: 24, scale: 12, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformClassificationOffers", x => x.OperationId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformClassificationOffers_AttemptId",
                schema: "platform",
                table: "PlatformClassificationOffers",
                column: "AttemptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlatformClassificationOffers_Reference",
                schema: "platform",
                table: "PlatformClassificationOffers",
                column: "Reference",
                unique: true);

            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE ON TABLE platform."OpenRouterConnections", platform."PlatformClassificationOffers" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.DropTable(
                name: "OpenRouterConnections",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "PlatformClassificationOffers",
                schema: "platform");
        }
    }
}
