using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskIncidents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<int>(
                name: "DailyIncidentLimit",
                schema: "platform",
                table: "HelpdeskSettings",
                type: "integer",
                nullable: false,
                defaultValue: 20);

            migrationBuilder.CreateTable(
                name: "HelpdeskIncidents",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Fingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ClosedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Resolution = table.Column<Guid>(type: "uuid", nullable: true),
                    ReopenedResolution = table.Column<Guid>(type: "uuid", nullable: true),
                    Occurrences = table.Column<long>(type: "bigint", nullable: false),
                    SummaryPending = table.Column<bool>(type: "boolean", nullable: false),
                    Status = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Category = table.Column<string>(type: "text", nullable: false),
                    EventId = table.Column<int>(type: "integer", nullable: false),
                    ExceptionType = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskIncidents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HelpdeskIncidentSummaries",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reference = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    OccurredAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Status = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskIncidentSummaries", x => new { x.TenantId, x.Id });
                });

            migrationBuilder.Sql("""ALTER TABLE platform."HelpdeskSettings" ADD CONSTRAINT "CK_HelpdeskSettings_DailyIncidentLimit" CHECK ("DailyIncidentLimit" >= 0) NOT VALID;""");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskIncidents_ClosedAtUtc_Id",
                schema: "platform",
                table: "HelpdeskIncidents",
                columns: new[] { "ClosedAtUtc", "Id" },
                filter: "\"ClosedAtUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskIncidents_Id",
                schema: "platform",
                table: "HelpdeskIncidents",
                column: "Id",
                filter: "\"SummaryPending\"");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskIncidents_LastChangedAtUtc_Id",
                schema: "platform",
                table: "HelpdeskIncidents",
                columns: new[] { "LastChangedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskIncidents_OccurredAtUtc_Id",
                schema: "platform",
                table: "HelpdeskIncidents",
                columns: new[] { "OccurredAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskIncidents_OrganizationId_Fingerprint",
                schema: "platform",
                table: "HelpdeskIncidents",
                columns: new[] { "OrganizationId", "Fingerprint" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskIncidents_OrganizationId_OccurredAtUtc_Id",
                schema: "platform",
                table: "HelpdeskIncidents",
                columns: new[] { "OrganizationId", "OccurredAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskIncidentSummaries_TenantId_OccurredAtUtc_Id",
                schema: "tenant",
                table: "HelpdeskIncidentSummaries",
                columns: new[] { "TenantId", "OccurredAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskIncidentSummaries_TenantId_Reference_Id",
                schema: "tenant",
                table: "HelpdeskIncidentSummaries",
                columns: new[] { "TenantId", "Reference", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskIncidentSummaries_TenantId_Status_Id",
                schema: "tenant",
                table: "HelpdeskIncidentSummaries",
                columns: new[] { "TenantId", "Status", "Id" });

            migrationBuilder.EnableTenantRls("tenant", "HelpdeskIncidentSummaries");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."HelpdeskIncidentSummaries" TO mt_app;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform."HelpdeskIncidents" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."HelpdeskIncidents", tenant."HelpdeskIncidentSummaries", platform."HelpdeskSettings" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskIncidentSummaries" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM platform."HelpdeskIncidents") OR EXISTS (SELECT FROM tenant."HelpdeskIncidentSummaries") OR EXISTS (SELECT FROM platform."HelpdeskSettings" WHERE "DailyIncidentLimit" <> 20) THEN RAISE EXCEPTION 'Cannot remove helpdesk incident data'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskIncidentSummaries" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "HelpdeskIncidents",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "HelpdeskIncidentSummaries",
                schema: "tenant");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HelpdeskSettings_DailyIncidentLimit",
                schema: "platform",
                table: "HelpdeskSettings");

            migrationBuilder.DropColumn(
                name: "DailyIncidentLimit",
                schema: "platform",
                table: "HelpdeskSettings");
        }
    }
}
