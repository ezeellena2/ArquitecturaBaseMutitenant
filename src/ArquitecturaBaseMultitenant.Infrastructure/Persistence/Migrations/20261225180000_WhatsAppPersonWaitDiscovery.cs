using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El descubrimiento de «Chats esperando» con el criterio de quién espera a una persona: solo organizaciones activas, sin los chats
    /// que contesta el asistente y con las marcas de los equipos que ya no avisan. Va con otro nombre porque devuelve otra cosa:
    /// <c>list_whatsapp_organizations_with_due_waiting_notices</c> queda para la versión anterior, que convive (ADR 0060). Usa las
    /// políticas <c>whatsapp_waiting_notice_discovery</c>, que ya están.
    /// </summary>
    public partial class WhatsAppPersonWaitDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_due_person_waits(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH organizations AS (SELECT b."Id" AS id, EXISTS (SELECT 1 FROM platform."TenantFeatures" tf WHERE tf."TenantId" = b."Id" AND tf."FeatureKey" = 'assistant' AND tf."Enabled" AND (tf."ExpiresAtUtc" IS NULL OR at_utc < tf."ExpiresAtUtc")) AS assistant_attends FROM platform."Tenants" b WHERE b."Kind" = 'Business' AND b."Status" = 'Active' AND b."Id" IN (SELECT ch."OrganizationId" FROM identity."WhatsAppChannels" ch WHERE ch."OrganizationId" IS NOT NULL AND ch."Status" <> 'Disconnected') AND EXISTS (SELECT 1 FROM platform."TenantFeatures" tf WHERE tf."TenantId" = b."Id" AND tf."FeatureKey" = 'whatsapp' AND tf."Enabled" AND (tf."ExpiresAtUtc" IS NULL OR at_utc < tf."ExpiresAtUtc"))) SELECT o.id FROM organizations o WHERE EXISTS (SELECT 1 FROM tenant."WhatsAppTeams" t WHERE t."TenantId" = o.id AND t."NotifyAfterMinutes" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM tenant."WhatsAppTeamNotices" n WHERE n."TenantId" = t."TenantId" AND n."TeamId" = t."Id") AND EXISTS (SELECT 1 FROM tenant."WhatsAppChats" c WHERE c."TenantId" = t."TenantId" AND c."TeamId" = t."Id" AND c."AssigneeUserId" IS NULL AND c."WaitingSinceUtc" IS NOT NULL AND (c."AttentionMode" = 'Person' OR (c."AwaitingReply" AND NOT o.assistant_attends)) AND c."WaitingSinceUtc" + pg_catalog.make_interval(mins => t."NotifyAfterMinutes") <= at_utc)) OR EXISTS (SELECT 1 FROM tenant."WhatsAppTeamNotices" n JOIN tenant."WhatsAppTeams" t ON t."TenantId" = n."TenantId" AND t."Id" = n."TeamId" WHERE n."TenantId" = o.id AND (t."NotifyAfterMinutes" IS NULL OR NOT EXISTS (SELECT 1 FROM tenant."WhatsAppChats" c WHERE c."TenantId" = n."TenantId" AND c."TeamId" = n."TeamId" AND c."AssigneeUserId" IS NULL AND c."WaitingSinceUtc" IS NOT NULL AND (c."AttentionMode" = 'Person' OR (c."AwaitingReply" AND NOT o.assistant_attends))))) ORDER BY o.id $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_due_person_waits(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_due_person_waits(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_due_person_waits(timestamp with time zone);");
        }
    }
}
