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

            migrationBuilder.CreateIndex(
                name: "IX_ModuleOffers_FeatureKey",
                schema: "platform",
                table: "ModuleOffers",
                column: "FeatureKey",
                unique: true);
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON platform."ModuleOffers" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."TenantFeatures", platform."ModuleOffers" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."TenantFeatures" WHERE "EnabledSinceUtc" IS NOT NULL OR "EndedAtUtc" IS NOT NULL) OR EXISTS (SELECT 1 FROM platform."ModuleOffers") THEN RAISE EXCEPTION 'Module activity cannot be represented by the previous schema.'; END IF; END $$;""");
            migrationBuilder.DropTable(
                name: "ModuleOffers",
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
