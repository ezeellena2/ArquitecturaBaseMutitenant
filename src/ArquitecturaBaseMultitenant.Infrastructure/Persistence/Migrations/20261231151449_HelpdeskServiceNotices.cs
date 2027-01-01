using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskServiceNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<DateTime>(
                name: "MutedUntilUtc",
                schema: "tenant",
                table: "HelpdeskParticipants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "tenant",
                table: "HelpdeskParticipants",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateTable(
                name: "HelpdeskNoticeDeliveries",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    FactId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskNoticeDeliveries", x => new { x.TenantId, x.UserId, x.PeriodId, x.FactId });
                    table.ForeignKey(
                        name: "FK_HelpdeskNoticeDeliveries_HelpdeskFacts_TenantId_FactId",
                        columns: x => new { x.TenantId, x.FactId },
                        principalSchema: "tenant",
                        principalTable: "HelpdeskFacts",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_HelpdeskNoticeDeliveries_HelpdeskParticipants_TenantId_Requ~",
                        columns: x => new { x.TenantId, x.RequestId, x.UserId, x.PeriodId },
                        principalSchema: "tenant",
                        principalTable: "HelpdeskParticipants",
                        principalColumns: new[] { "TenantId", "RequestId", "UserId", "PeriodId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HelpdeskNoticePreferences",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reply = table.Column<bool>(type: "boolean", nullable: false),
                    Resolution = table.Column<bool>(type: "boolean", nullable: false),
                    Reopening = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskNoticePreferences", x => new { x.TenantId, x.UserId, x.PeriodId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskNoticeDeliveries_TenantId_FactId",
                schema: "tenant",
                table: "HelpdeskNoticeDeliveries",
                columns: new[] { "TenantId", "FactId" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskNoticeDeliveries_TenantId_MessageId",
                schema: "tenant",
                table: "HelpdeskNoticeDeliveries",
                columns: new[] { "TenantId", "MessageId" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskNoticeDeliveries_TenantId_RequestId_UserId_PeriodId",
                schema: "tenant",
                table: "HelpdeskNoticeDeliveries",
                columns: new[] { "TenantId", "RequestId", "UserId", "PeriodId" });

            migrationBuilder.EnableTenantRls("tenant", "HelpdeskNoticePreferences");
            migrationBuilder.EnableTenantRls("tenant", "HelpdeskNoticeDeliveries");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."HelpdeskNoticePreferences" TO mt_app;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, DELETE ON TABLE tenant."HelpdeskNoticeDeliveries" TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."HelpdeskNoticePreferences", tenant."HelpdeskNoticeDeliveries", tenant."HelpdeskParticipants" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskNoticePreferences" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskNoticeDeliveries" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskParticipants" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM tenant."HelpdeskNoticePreferences") OR EXISTS (SELECT FROM tenant."HelpdeskNoticeDeliveries") OR EXISTS (SELECT FROM tenant."HelpdeskParticipants" WHERE "MutedUntilUtc" IS NOT NULL) THEN RAISE EXCEPTION 'Cannot remove helpdesk notice data'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskNoticePreferences" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskNoticeDeliveries" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskParticipants" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "HelpdeskNoticeDeliveries",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "HelpdeskNoticePreferences",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "MutedUntilUtc",
                schema: "tenant",
                table: "HelpdeskParticipants");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "tenant",
                table: "HelpdeskParticipants");
        }
    }
}
