using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ModuleOffersAndRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<DateTime>(
                name: "EnabledSinceUtc",
                schema: "platform",
                table: "TenantFeatures",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "EndedAtUtc",
                schema: "platform",
                table: "TenantFeatures",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ModuleOffers",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    FeatureKey = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    IsOffered = table.Column<bool>(type: "boolean", nullable: false),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModuleOffers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ModuleRequests",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    FeatureKey = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DecidedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    PublicReason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ExpiresOn = table.Column<DateOnly>(type: "date", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ModuleRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ModuleRequests_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ModuleOffers_FeatureKey",
                schema: "platform",
                table: "ModuleOffers",
                column: "FeatureKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ModuleRequests_RequestedAtUtc_Id",
                schema: "platform",
                table: "ModuleRequests",
                columns: new[] { "RequestedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ModuleRequests_State_Id",
                schema: "platform",
                table: "ModuleRequests",
                columns: new[] { "State", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ModuleRequests_State_RequestedAtUtc_Id",
                schema: "platform",
                table: "ModuleRequests",
                columns: new[] { "State", "RequestedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ModuleRequests_TenantId_FeatureKey_RequestedAtUtc_Id",
                schema: "platform",
                table: "ModuleRequests",
                columns: new[] { "TenantId", "FeatureKey", "RequestedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "UX_ModuleRequests_Pending",
                schema: "platform",
                table: "ModuleRequests",
                columns: new[] { "TenantId", "FeatureKey" },
                unique: true,
                filter: "\"State\" = 'Pending'");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON platform."ModuleOffers" TO mt_app;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON platform."ModuleRequests" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."TenantFeatures", platform."ModuleOffers", platform."ModuleRequests" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."TenantFeatures" WHERE "EnabledSinceUtc" IS NOT NULL OR "EndedAtUtc" IS NOT NULL) OR EXISTS (SELECT 1 FROM platform."ModuleOffers") OR EXISTS (SELECT 1 FROM platform."ModuleRequests") THEN RAISE EXCEPTION 'Module activity cannot be represented by the previous schema.'; END IF; END $$;""");
            migrationBuilder.DropTable(
                name: "ModuleOffers",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "ModuleRequests",
                schema: "platform");

            migrationBuilder.DropColumn(
                name: "EnabledSinceUtc",
                schema: "platform",
                table: "TenantFeatures");

            migrationBuilder.DropColumn(
                name: "EndedAtUtc",
                schema: "platform",
                table: "TenantFeatures");
        }
    }
}
