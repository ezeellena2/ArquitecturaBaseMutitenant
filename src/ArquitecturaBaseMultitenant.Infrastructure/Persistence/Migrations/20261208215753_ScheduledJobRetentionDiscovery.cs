using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Descubrimiento global previo (<c>SECURITY DEFINER</c>, <c>search_path = pg_catalog</c>, <c>SETOF uuid</c>) e índices de apoyo
    /// creados con <c>CONCURRENTLY</c> para los cinco trabajos recurrentes multi-alcance (ADR 0077 §2, KAN-456):
    /// <c>AssistantRetentionJob</c>, <c>InvitationExpiryJob</c>, <c>InvitationRetentionJob</c>, <c>WhatsAppFlowSessionCleanupJob</c> y
    /// <c>WhatsAppMessageRetentionJob</c>. Puramente aditiva: convive con la versión anterior (ADR 0060).
    /// </summary>
    public partial class ScheduledJobRetentionDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS engagement."IX_WhatsAppLinkedMessages_RetainedContent";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppLinkedMessages_RetainedContent" ON engagement."WhatsAppLinkedMessages" ("BusinessTenantId", "CreatedAtUtc", "Id") WHERE "Text" IS NOT NULL OR "FormCard" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_ActiveOffer";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppFlowSessions_ActiveOffer" ON tenant."WhatsAppFlowSessions" ("TenantId", "ExpiresAtUtc", "Id") WHERE "ProtectedOffer" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS engagement."IX_WhatsAppConversationLinks_RetainedPreview";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppConversationLinks_RetainedPreview" ON engagement."WhatsAppConversationLinks" ("BusinessTenantId", "LastMessageAtUtc", "Id") WHERE "LastMessagePreview" IS NOT NULL OR "LastFormName" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChats_RetainedPreview";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChats_RetainedPreview" ON tenant."WhatsAppChats" ("TenantId", "LastMessageAtUtc", "Id") WHERE "LastMessagePreview" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_RetainedContent";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppChatMessages_RetainedContent" ON tenant."WhatsAppChatMessages" ("TenantId", "CreatedAtUtc", "Id") WHERE "Text" IS NOT NULL OR "AuthorName" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_ClosedDiscovery";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Invitations_ClosedDiscovery" ON tenant."Invitations" ("IssuedAtUtc", "TenantId", "Id") WHERE "Status" <> 'Pending';""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_MemberDestinationHistory";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Invitations_MemberDestinationHistory" ON tenant."Invitations" ("TenantId", "MemberId", "Destination", "IssuedAtUtc", "Id");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_UnrecordedExpiry";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_Invitations_UnrecordedExpiry" ON tenant."Invitations" ("ExpiresAtUtc", "TenantId", "Id") WHERE "ExpiryRecordedAtUtc" IS NULL AND "Status" IN ('Pending', 'Revoked');""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AssistantConversationActivities_RetentionDiscovery";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AssistantConversationActivities_RetentionDiscovery" ON tenant."AssistantConversationActivities" ("LastActivityAtUtc", "TenantId", "Id");""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AssistantAttachments_UnboundDiscovery";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_AssistantAttachments_UnboundDiscovery" ON tenant."AssistantAttachments" ("CreatedAtUtc", "TenantId", "Id") WHERE "MessageId" IS NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("CREATE POLICY assistant_retention_discovery ON tenant.\"AssistantConversations\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY assistant_retention_discovery ON tenant.\"AssistantConversationActivities\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY assistant_retention_discovery ON tenant.\"AssistantAttachments\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY assistant_retention_discovery ON tenant.\"AssistantFileCleanups\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY invitation_discovery ON tenant.\"Invitations\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_flow_session_cleanup_discovery ON tenant.\"WhatsAppFlowSessions\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_chat_retention_discovery ON tenant.\"WhatsAppOrganizationSettings\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_chat_retention_discovery ON tenant.\"WhatsAppChatMessages\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_chat_retention_discovery ON tenant.\"WhatsAppChats\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_chat_retention_discovery ON engagement.\"WhatsAppConversationLinks\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_chat_retention_discovery ON engagement.\"WhatsAppLinkedMessages\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_assistant_tenants_with_due_retention(cutoff_utc timestamp with time zone, unbound_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT due.id FROM (SELECT c.\"TenantId\" AS id FROM tenant.\"AssistantConversationActivities\" a JOIN tenant.\"AssistantConversations\" c ON c.\"TenantId\" = a.\"TenantId\" AND c.\"Id\" = a.\"Id\" WHERE NOT c.\"IsSaved\" AND a.\"LastActivityAtUtc\" <= cutoff_utc UNION SELECT att.\"TenantId\" AS id FROM tenant.\"AssistantAttachments\" att WHERE att.\"MessageId\" IS NULL AND att.\"CreatedAtUtc\" < unbound_before_utc UNION SELECT cl.\"TenantId\" AS id FROM tenant.\"AssistantFileCleanups\" cl) AS due ORDER BY due.id $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_assistant_tenants_with_due_retention(timestamp with time zone, timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_assistant_tenants_with_due_retention(timestamp with time zone, timestamp with time zone) TO mt_app;");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_organizations_with_unrecorded_invitation_expiries(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT i.\"TenantId\" FROM tenant.\"Invitations\" i JOIN platform.\"Tenants\" t ON t.\"Id\" = i.\"TenantId\" WHERE t.\"Kind\" = 'Business' AND t.\"Status\" = 'Active' AND i.\"ExpiryRecordedAtUtc\" IS NULL AND i.\"ExpiresAtUtc\" <= at_utc AND (i.\"Status\" = 'Pending' OR (i.\"Status\" = 'Revoked' AND i.\"RevokedAtUtc\" >= i.\"ExpiresAtUtc\")) ORDER BY i.\"TenantId\" $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_organizations_with_unrecorded_invitation_expiries(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_unrecorded_invitation_expiries(timestamp with time zone) TO mt_app;");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_organizations_with_expired_closed_invitations(closed_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT closed.\"TenantId\" FROM tenant.\"Invitations\" closed JOIN platform.\"Tenants\" t ON t.\"Id\" = closed.\"TenantId\" WHERE t.\"Kind\" = 'Business' AND closed.\"Status\" <> 'Pending' AND closed.\"IssuedAtUtc\" < closed_before_utc AND LEAST(COALESCE(closed.\"AcceptedAtUtc\", closed.\"RevokedAtUtc\", closed.\"ExpiresAtUtc\"), closed.\"ExpiresAtUtc\") < closed_before_utc AND NOT (closed.\"Status\" = 'Revoked' AND closed.\"ExpiryRecordedAtUtc\" IS NULL AND closed.\"RevokedAtUtc\" IS NOT NULL AND closed.\"RevokedAtUtc\" >= closed.\"ExpiresAtUtc\") AND EXISTS (SELECT 1 FROM tenant.\"Invitations\" newer WHERE newer.\"TenantId\" = closed.\"TenantId\" AND newer.\"MemberId\" = closed.\"MemberId\" AND newer.\"Destination\" = closed.\"Destination\" AND (newer.\"IssuedAtUtc\", newer.\"Id\") > (closed.\"IssuedAtUtc\", closed.\"Id\")) ORDER BY closed.\"TenantId\" $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_organizations_with_expired_closed_invitations(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_organizations_with_expired_closed_invitations(timestamp with time zone) TO mt_app;");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_whatsapp_organizations_with_expired_flow_offers(at_utc timestamp with time zone, abandoned_before_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT s.\"TenantId\" FROM tenant.\"WhatsAppFlowSessions\" s JOIN platform.\"Tenants\" t ON t.\"Id\" = s.\"TenantId\" WHERE t.\"Kind\" = 'Business' AND s.\"ProtectedOffer\" IS NOT NULL AND (s.\"State\" <> 'Pending' OR (s.\"ExpiresAtUtc\" <= at_utc AND (s.\"ResponseMessageId\" IS NULL OR s.\"ExpiresAtUtc\" <= abandoned_before_utc))) ORDER BY s.\"TenantId\" $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_expired_flow_offers(timestamp with time zone, timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_expired_flow_offers(timestamp with time zone, timestamp with time zone) TO mt_app;");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS (SELECT COALESCE((SELECT ps.\"MaxOrganizationChatRetentionDays\" FROM platform.\"WhatsAppPlatformSettings\" ps LIMIT 1), 3650) AS max_days), org_cutoffs AS (SELECT t.\"Id\" AS tenant_id, at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(os.\"ChatRetentionDays\", 90), pl.max_days)) AS before_utc FROM platform.\"Tenants\" t CROSS JOIN platform_limit pl LEFT JOIN tenant.\"WhatsAppOrganizationSettings\" os ON os.\"TenantId\" = t.\"Id\" WHERE t.\"Kind\" = 'Business') SELECT DISTINCT oc.tenant_id FROM org_cutoffs oc WHERE EXISTS (SELECT 1 FROM tenant.\"WhatsAppChatMessages\" m WHERE m.\"TenantId\" = oc.tenant_id AND (m.\"Text\" IS NOT NULL OR m.\"AuthorName\" IS NOT NULL) AND m.\"CreatedAtUtc\" <= oc.before_utc) OR EXISTS (SELECT 1 FROM tenant.\"WhatsAppChats\" c WHERE c.\"TenantId\" = oc.tenant_id AND c.\"LastMessagePreview\" IS NOT NULL AND c.\"LastMessageAtUtc\" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement.\"WhatsAppConversationLinks\" l WHERE l.\"BusinessTenantId\" = oc.tenant_id AND (l.\"LastMessagePreview\" IS NOT NULL OR l.\"LastFormName\" IS NOT NULL) AND l.\"LastMessageAtUtc\" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement.\"WhatsAppLinkedMessages\" lm WHERE lm.\"BusinessTenantId\" = oc.tenant_id AND (lm.\"Text\" IS NOT NULL OR lm.\"FormCard\" IS NOT NULL) AND lm.\"CreatedAtUtc\" <= oc.before_utc) ORDER BY oc.tenant_id $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AssistantAttachments_UnboundDiscovery";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_AssistantConversationActivities_RetentionDiscovery";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_UnrecordedExpiry";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_MemberDestinationHistory";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_Invitations_ClosedDiscovery";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChatMessages_RetainedContent";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppChats_RetainedPreview";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS engagement."IX_WhatsAppConversationLinks_RetainedPreview";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS tenant."IX_WhatsAppFlowSessions_ActiveOffer";""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS engagement."IX_WhatsAppLinkedMessages_RetainedContent";""", suppressTransaction: true);
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(timestamp with time zone);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_expired_flow_offers(timestamp with time zone, timestamp with time zone);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_expired_closed_invitations(timestamp with time zone);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_organizations_with_unrecorded_invitation_expiries(timestamp with time zone);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_assistant_tenants_with_due_retention(timestamp with time zone, timestamp with time zone);");
            migrationBuilder.Sql("DROP POLICY whatsapp_chat_retention_discovery ON engagement.\"WhatsAppLinkedMessages\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_chat_retention_discovery ON engagement.\"WhatsAppConversationLinks\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_chat_retention_discovery ON tenant.\"WhatsAppChats\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_chat_retention_discovery ON tenant.\"WhatsAppChatMessages\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_chat_retention_discovery ON tenant.\"WhatsAppOrganizationSettings\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_flow_session_cleanup_discovery ON tenant.\"WhatsAppFlowSessions\";");
            migrationBuilder.Sql("DROP POLICY invitation_discovery ON tenant.\"Invitations\";");
            migrationBuilder.Sql("DROP POLICY assistant_retention_discovery ON tenant.\"AssistantFileCleanups\";");
            migrationBuilder.Sql("DROP POLICY assistant_retention_discovery ON tenant.\"AssistantAttachments\";");
            migrationBuilder.Sql("DROP POLICY assistant_retention_discovery ON tenant.\"AssistantConversationActivities\";");
            migrationBuilder.Sql("DROP POLICY assistant_retention_discovery ON tenant.\"AssistantConversations\";");
        }
    }
}
