using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Plantillas de WhatsApp al cambiar y una vez por día (KAN-703): cuándo se pidió sincronizar cada cuenta y el
    /// descubrimiento de las organizaciones a las que les falta alguna en una cuenta vigente.
    /// </summary>
    public partial class WhatsAppTemplateRefreshes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.CreateTable(
                name: "WhatsAppTemplateRefreshes",
                schema: "identity",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WabaId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppTemplateRefreshes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppTemplateRefreshes_WabaId",
                schema: "identity",
                table: "WhatsAppTemplateRefreshes",
                column: "WabaId",
                unique: true);

            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON identity.\"WhatsAppTemplateRefreshes\" TO mt_app;");
            migrationBuilder.Sql("""CREATE POLICY whatsapp_missing_template_discovery ON tenant."WhatsAppTemplates" FOR SELECT TO mt_owner USING (true);""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_organizations_with_missing_whatsapp_templates(now_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT template."TenantId" FROM tenant."WhatsAppTemplates" AS template JOIN identity."WhatsAppChannels" AS channel ON channel."OrganizationId" = template."TenantId" AND channel."Status" <> 'Disconnected' WHERE EXISTS (SELECT 1 FROM platform."TenantFeatures" AS feature WHERE feature."TenantId" = template."TenantId" AND feature."FeatureKey" = 'whatsapp' AND feature."Enabled" AND (feature."ExpiresAtUtc" IS NULL OR feature."ExpiresAtUtc" > now_utc)) AND NOT EXISTS (SELECT 1 FROM identity."WhatsAppTemplateStates" AS state WHERE state."WabaId" = channel."WabaId" AND state."MetaName" = template."MetaName" AND state."MetaLanguage" = template."MetaLanguage" AND NOT state."IsUnowned" AND NOT state."PendingDeletion") AND NOT EXISTS (SELECT 1 FROM identity."WhatsAppTemplateStates" AS removal WHERE removal."WabaId" = channel."WabaId" AND removal."MetaName" = template."MetaName" AND removal."PendingDeletion") ORDER BY template."TenantId" $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_organizations_with_missing_whatsapp_templates(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_missing_whatsapp_templates(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_missing_whatsapp_templates(timestamp with time zone);");
            migrationBuilder.Sql("""DROP POLICY whatsapp_missing_template_discovery ON tenant."WhatsAppTemplates";""");

            migrationBuilder.DropTable(
                name: "WhatsAppTemplateRefreshes",
                schema: "identity");
        }
    }
}
