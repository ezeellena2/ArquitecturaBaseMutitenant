using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Descubrimiento global de organizaciones con trabajo vencido en los tres trabajos recurrentes por minuto de WhatsApp
    /// (ADR 0076, B14, KAN-419 a KAN-421): políticas solo de lectura para <c>mt_owner</c> sobre las seis tablas de <c>tenant</c>
    /// consultadas y tres funciones <c>SECURITY DEFINER</c> con <c>search_path = pg_catalog</c> que devuelven únicamente
    /// <c>SETOF uuid</c> (<c>OrganizationId</c>). Puramente aditiva: convive con la versión anterior (ADR 0060).
    /// </summary>
    public partial class WhatsAppDueOrganizationDiscovery : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("CREATE POLICY whatsapp_waiting_notice_discovery ON tenant.\"WhatsAppTeams\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_waiting_notice_discovery ON tenant.\"WhatsAppChats\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_waiting_notice_discovery ON tenant.\"WhatsAppTeamNotices\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_broadcast_discovery ON tenant.\"WhatsAppBroadcasts\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_broadcast_discovery ON tenant.\"WhatsAppBroadcastRecipients\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE POLICY whatsapp_flow_deprecation_discovery ON tenant.\"WhatsAppFlowBindings\" FOR SELECT TO mt_owner USING (true);");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_whatsapp_organizations_with_due_waiting_notices(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT ch.\"OrganizationId\" FROM identity.\"WhatsAppChannels\" ch WHERE ch.\"OrganizationId\" IS NOT NULL AND ch.\"Status\" <> 'Disconnected' AND EXISTS (SELECT 1 FROM platform.\"TenantFeatures\" tf WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL OR at_utc < tf.\"ExpiresAtUtc\")) AND (EXISTS (SELECT 1 FROM tenant.\"WhatsAppTeams\" t WHERE t.\"TenantId\" = ch.\"OrganizationId\" AND t.\"NotifyAfterMinutes\" IS NOT NULL AND NOT EXISTS (SELECT 1 FROM tenant.\"WhatsAppTeamNotices\" n WHERE n.\"TenantId\" = t.\"TenantId\" AND n.\"TeamId\" = t.\"Id\") AND EXISTS (SELECT 1 FROM tenant.\"WhatsAppChats\" c WHERE c.\"TenantId\" = t.\"TenantId\" AND c.\"TeamId\" = t.\"Id\" AND c.\"AssigneeUserId\" IS NULL AND c.\"WaitingSinceUtc\" IS NOT NULL AND c.\"WaitingSinceUtc\" + pg_catalog.make_interval(mins => t.\"NotifyAfterMinutes\") <= at_utc)) OR EXISTS (SELECT 1 FROM tenant.\"WhatsAppTeamNotices\" n WHERE n.\"TenantId\" = ch.\"OrganizationId\" AND NOT EXISTS (SELECT 1 FROM tenant.\"WhatsAppChats\" c WHERE c.\"TenantId\" = n.\"TenantId\" AND c.\"TeamId\" = n.\"TeamId\" AND c.\"AssigneeUserId\" IS NULL AND c.\"WaitingSinceUtc\" IS NOT NULL))) ORDER BY ch.\"OrganizationId\" $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_due_waiting_notices(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_due_waiting_notices(timestamp with time zone) TO mt_app;");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_whatsapp_organizations_with_due_broadcasts(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT ch.\"OrganizationId\" FROM identity.\"WhatsAppChannels\" ch WHERE ch.\"OrganizationId\" IS NOT NULL AND ch.\"Status\" <> 'Disconnected' AND ((EXISTS (SELECT 1 FROM platform.\"TenantFeatures\" tf WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL OR at_utc < tf.\"ExpiresAtUtc\")) AND EXISTS (SELECT 1 FROM tenant.\"WhatsAppBroadcasts\" b WHERE b.\"TenantId\" = ch.\"OrganizationId\" AND (b.\"Status\" = 'Sending' OR (b.\"Status\" = 'Scheduled' AND (b.\"ScheduledAtUtc\" IS NULL OR b.\"ScheduledAtUtc\" <= at_utc))))) OR (EXISTS (SELECT 1 FROM platform.\"OutboxMessages\" m JOIN tenant.\"WhatsAppBroadcastRecipients\" r ON r.\"TenantId\" = m.\"TenantId\" AND r.\"OutboxMessageId\" = m.\"Id\" JOIN tenant.\"WhatsAppBroadcasts\" b ON b.\"TenantId\" = r.\"TenantId\" AND b.\"Id\" = r.\"BroadcastId\" WHERE m.\"Priority\" = 1 AND m.\"TenantId\" = ch.\"OrganizationId\" AND m.\"Channel\" = 'whatsapp' AND m.\"Status\" IN ('Pending', 'Failed') AND m.\"NextAttemptAtUtc\" IS NOT NULL AND m.\"LeaseId\" IS NULL AND r.\"Status\" IN ('Sent', 'Replied') AND (NOT EXISTS (SELECT 1 FROM platform.\"TenantFeatures\" tf WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL OR at_utc < tf.\"ExpiresAtUtc\")) OR b.\"Status\" IN ('Paused', 'Cancelled') OR EXISTS (SELECT 1 FROM tenant.\"WhatsAppBroadcasts\" bp WHERE bp.\"TenantId\" = ch.\"OrganizationId\" AND bp.\"Status\" = 'Paused') OR EXISTS (SELECT 1 FROM identity.\"WhatsAppChannels\" c2 WHERE c2.\"OrganizationId\" = ch.\"OrganizationId\" AND c2.\"Status\" <> 'Disconnected' AND NOT (c2.\"Status\" IN ('Connected', 'Restricted') AND NOT c2.\"IsPermanentlyRestricted\" AND (c2.\"RestrictedUntilUtc\" IS NULL OR c2.\"RestrictedUntilUtc\" <= at_utc))))))) ORDER BY ch.\"OrganizationId\" $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_due_broadcasts(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_due_broadcasts(timestamp with time zone) TO mt_app;");
            migrationBuilder.Sql("CREATE FUNCTION tenant.list_whatsapp_organizations_with_due_flow_deprecations(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT ch.\"OrganizationId\" FROM identity.\"WhatsAppChannels\" ch WHERE ch.\"OrganizationId\" IS NOT NULL AND EXISTS (SELECT 1 FROM platform.\"TenantFeatures\" tf WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL OR at_utc < tf.\"ExpiresAtUtc\")) AND EXISTS (SELECT 1 FROM tenant.\"WhatsAppFlowBindings\" b WHERE b.\"TenantId\" = ch.\"OrganizationId\" AND b.\"MetaFlowId\" IS NOT NULL AND ((b.\"State\" = 'Published' AND b.\"DeprecatedAtUtc\" IS NULL) OR (b.\"State\" = 'Failed' AND b.\"Step\" IN ('Publish', 'Verify'))) AND ((b.\"DeprecationState\" IS NULL AND (b.\"DeprecationNextCheckAtUtc\" IS NULL OR b.\"DeprecationNextCheckAtUtc\" <= at_utc)) OR (b.\"DeprecationState\" IN ('Pending', 'Uncertain') AND b.\"DeprecationNextCheckAtUtc\" <= at_utc))) ORDER BY ch.\"OrganizationId\" $function$;");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_due_flow_deprecations(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_due_flow_deprecations(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_due_flow_deprecations(timestamp with time zone);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_due_broadcasts(timestamp with time zone);");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_due_waiting_notices(timestamp with time zone);");
            migrationBuilder.Sql("DROP POLICY whatsapp_flow_deprecation_discovery ON tenant.\"WhatsAppFlowBindings\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_broadcast_discovery ON tenant.\"WhatsAppBroadcastRecipients\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_broadcast_discovery ON tenant.\"WhatsAppBroadcasts\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_waiting_notice_discovery ON tenant.\"WhatsAppTeamNotices\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_waiting_notice_discovery ON tenant.\"WhatsAppChats\";");
            migrationBuilder.Sql("DROP POLICY whatsapp_waiting_notice_discovery ON tenant.\"WhatsAppTeams\";");
        }
    }
}
