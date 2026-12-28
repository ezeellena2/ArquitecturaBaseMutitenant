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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."TenantFeatures" IN ACCESS EXCLUSIVE MODE; DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."TenantFeatures" WHERE "EnabledSinceUtc" IS NOT NULL OR "EndedAtUtc" IS NOT NULL) THEN RAISE EXCEPTION 'Module activation dates cannot be represented by the previous schema.'; END IF; END $$;""");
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
