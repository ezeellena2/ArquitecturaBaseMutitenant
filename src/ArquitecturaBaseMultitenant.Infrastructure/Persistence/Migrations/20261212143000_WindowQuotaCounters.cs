using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WindowQuotaCounters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.CreateTable(
                name: "WindowQuotaCounters",
                schema: "tenant",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Purpose = table.Column<int>(type: "integer", nullable: false),
                    WindowKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    SubjectHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Count = table.Column<int>(type: "integer", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WindowQuotaCounters", x => new { x.TenantId, x.Purpose, x.WindowKey, x.SubjectHash });
                    table.CheckConstraint("CK_WindowQuotaCounters_Count", "\"Count\" >= 0");
                    table.ForeignKey(
                        name: "FK_WindowQuotaCounters_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WindowQuotaCounters_ExpiresAtUtc_TenantId",
                schema: "tenant",
                table: "WindowQuotaCounters",
                columns: new[] { "ExpiresAtUtc", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_WindowQuotaCounters_TenantId_ExpiresAtUtc",
                schema: "tenant",
                table: "WindowQuotaCounters",
                columns: new[] { "TenantId", "ExpiresAtUtc" });

            migrationBuilder.EnableTenantRls("tenant", "WindowQuotaCounters");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."WindowQuotaCounters" TO mt_app;""");
            migrationBuilder.Sql("""CREATE POLICY window_quota_cleanup_discovery ON tenant."WindowQuotaCounters" FOR SELECT TO mt_owner USING (true);""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_organizations_with_expired_window_quotas(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT "TenantId" FROM tenant."WindowQuotaCounters" WHERE "ExpiresAtUtc" <= at_utc ORDER BY "TenantId" $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_organizations_with_expired_window_quotas(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_expired_window_quotas(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."WindowQuotaCounters" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WindowQuotaCounters" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WindowQuotaCounters" WHERE "Count" > 0 AND "ExpiresAtUtc" > pg_catalog.clock_timestamp()) THEN RAISE EXCEPTION 'Cannot downgrade while organization quota windows are still in use'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WindowQuotaCounters" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_expired_window_quotas(timestamp with time zone);");
            migrationBuilder.DropTable(
                name: "WindowQuotaCounters",
                schema: "tenant");
        }
    }
}
