using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IntegrationFeedbackRetention : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AddColumn<int>(
                name: "IntegrationFeedbackRetentionDays",
                schema: "platform",
                table: "PlatformSettings",
                type: "integer",
                nullable: false,
                defaultValue: 90);

            migrationBuilder.CreateTable(
                name: "IntegrationFeedback",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CredentialId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Tool = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    TraceId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IntegrationFeedback", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_IntegrationFeedback_IntegrationCredentials_TenantId_Credent~",
                        columns: x => new { x.TenantId, x.CredentialId },
                        principalSchema: "tenant",
                        principalTable: "IntegrationCredentials",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationFeedback_CreatedAtUtc_TenantId",
                schema: "tenant",
                table: "IntegrationFeedback",
                columns: new[] { "CreatedAtUtc", "TenantId" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationFeedback_CredentialFeed",
                schema: "tenant",
                table: "IntegrationFeedback",
                columns: new[] { "TenantId", "CredentialId", "CreatedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_IntegrationFeedback_TenantId_CreatedAtUtc_Id",
                schema: "tenant",
                table: "IntegrationFeedback",
                columns: new[] { "TenantId", "CreatedAtUtc", "Id" });

            migrationBuilder.EnableTenantRls("tenant", "IntegrationFeedback");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON tenant."IntegrationFeedback" TO mt_app;""");
            migrationBuilder.Sql("""CREATE POLICY integration_feedback_retention_discovery ON tenant."IntegrationFeedback" FOR SELECT TO mt_owner USING (true);""");
            // El único dato global de la purga es el ID del alcance que necesita trabajo.
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_organizations_with_expired_integration_feedback(before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT feedback."TenantId" FROM tenant."IntegrationFeedback" feedback WHERE feedback."CreatedAtUtc" <= before_utc ORDER BY feedback."TenantId" $function$;""");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION tenant.list_organizations_with_expired_integration_feedback(timestamp with time zone) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_expired_integration_feedback(timestamp with time zone) TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE platform."PlatformSettings", tenant."IntegrationFeedback" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."IntegrationFeedback" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."IntegrationFeedback") OR EXISTS (SELECT 1 FROM platform."PlatformSettings" WHERE "IntegrationFeedbackRetentionDays" <> 90) THEN RAISE EXCEPTION 'Integration feedback and non-default retention cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."IntegrationFeedback" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.list_organizations_with_expired_integration_feedback(timestamp with time zone);""");

            migrationBuilder.DropTable(
                name: "IntegrationFeedback",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "IntegrationFeedbackRetentionDays",
                schema: "platform",
                table: "PlatformSettings");
        }
    }
}
