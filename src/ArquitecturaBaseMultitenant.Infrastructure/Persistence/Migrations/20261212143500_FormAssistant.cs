using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FormAssistant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Excepción E23 de la ADR 0060: el perfil prellenado se incorpora en el primer corte que lo usa, antes del despliegue.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AddColumn<string>(
                name: "ProtectedPrefill",
                schema: "tenant",
                table: "WhatsAppFlowSessions",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SentByAssistant",
                schema: "tenant",
                table: "WhatsAppFlowSessions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "OfferWhen",
                schema: "tenant",
                table: "FormDefinitions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);


            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS (SELECT COALESCE((SELECT ps."MaxOrganizationChatRetentionDays" FROM platform."WhatsAppPlatformSettings" ps LIMIT 1), 3650) AS max_days), org_cutoffs AS (SELECT t."Id" AS tenant_id, at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(os."ChatRetentionDays", 90), pl.max_days)) AS before_utc FROM platform."Tenants" t CROSS JOIN platform_limit pl LEFT JOIN tenant."WhatsAppOrganizationSettings" os ON os."TenantId" = t."Id" WHERE t."Kind" = 'Business') SELECT DISTINCT oc.tenant_id FROM org_cutoffs oc WHERE EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" m WHERE m."TenantId" = oc.tenant_id AND (m."Text" IS NOT NULL OR m."AuthorName" IS NOT NULL) AND m."CreatedAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChats" c WHERE c."TenantId" = oc.tenant_id AND c."LastMessagePreview" IS NOT NULL AND c."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppConversationLinks" l WHERE l."BusinessTenantId" = oc.tenant_id AND (l."LastMessagePreview" IS NOT NULL OR l."LastFormName" IS NOT NULL) AND l."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppLinkedMessages" lm WHERE lm."BusinessTenantId" = oc.tenant_id AND (lm."Text" IS NOT NULL OR lm."FormCard" IS NOT NULL) AND lm."CreatedAtUtc" <= oc.before_utc) OR EXISTS ( SELECT 1 FROM tenant."WhatsAppChatFiles" f WHERE f."TenantId" = oc.tenant_id AND f."CreatedAtUtc" <= oc.before_utc ) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChatModeChanges" h WHERE h."TenantId" = oc.tenant_id AND h."ChangedAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM tenant."WhatsAppFlowSessions" s WHERE s."TenantId" = oc.tenant_id AND s."ProtectedPrefill" IS NOT NULL AND s."SentAtUtc" <= oc.before_utc) ORDER BY oc.tenant_id $function$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."FormDefinitions", tenant."WhatsAppFlowSessions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."FormDefinitions" WHERE "OfferWhen" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppFlowSessions" WHERE "SentByAssistant" OR "ProtectedPrefill" IS NOT NULL) THEN RAISE EXCEPTION 'FormAssistant cannot be reverted with saved offers or assistant sessions'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."FormDefinitions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppFlowSessions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS (SELECT COALESCE((SELECT ps."MaxOrganizationChatRetentionDays" FROM platform."WhatsAppPlatformSettings" ps LIMIT 1), 3650) AS max_days), org_cutoffs AS (SELECT t."Id" AS tenant_id, at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(os."ChatRetentionDays", 90), pl.max_days)) AS before_utc FROM platform."Tenants" t CROSS JOIN platform_limit pl LEFT JOIN tenant."WhatsAppOrganizationSettings" os ON os."TenantId" = t."Id" WHERE t."Kind" = 'Business') SELECT DISTINCT oc.tenant_id FROM org_cutoffs oc WHERE EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" m WHERE m."TenantId" = oc.tenant_id AND (m."Text" IS NOT NULL OR m."AuthorName" IS NOT NULL) AND m."CreatedAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChats" c WHERE c."TenantId" = oc.tenant_id AND c."LastMessagePreview" IS NOT NULL AND c."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppConversationLinks" l WHERE l."BusinessTenantId" = oc.tenant_id AND (l."LastMessagePreview" IS NOT NULL OR l."LastFormName" IS NOT NULL) AND l."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppLinkedMessages" lm WHERE lm."BusinessTenantId" = oc.tenant_id AND (lm."Text" IS NOT NULL OR lm."FormCard" IS NOT NULL) AND lm."CreatedAtUtc" <= oc.before_utc) OR EXISTS ( SELECT 1 FROM tenant."WhatsAppChatFiles" f WHERE f."TenantId" = oc.tenant_id AND f."CreatedAtUtc" <= oc.before_utc ) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChatModeChanges" h WHERE h."TenantId" = oc.tenant_id AND h."ChangedAtUtc" <= oc.before_utc) ORDER BY oc.tenant_id $function$;""");

            migrationBuilder.DropColumn(
                name: "ProtectedPrefill",
                schema: "tenant",
                table: "WhatsAppFlowSessions");

            migrationBuilder.DropColumn(
                name: "SentByAssistant",
                schema: "tenant",
                table: "WhatsAppFlowSessions");

            migrationBuilder.DropColumn(
                name: "OfferWhen",
                schema: "tenant",
                table: "FormDefinitions");
        }
    }
}
