using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El descubrimiento de la vuelta de difusiones suma lo que quedó atado a un número que ya no manda: lo que la cola retuvo por
    /// su número, aunque los demás estén sanos, y las organizaciones que se quedaron sin ninguno. Es otra función y no un
    /// reemplazo: la versión anterior, que convive durante el despliegue (ADR 0060), daría por no enviados a los pendientes de una
    /// organización sin números si la suya se la mostrara.
    /// </summary>
    public partial class WhatsAppBroadcastNumberRecovery : Migration
    {
        private const string Definition = "CREATE FUNCTION tenant.list_whatsapp_organizations_with_broadcast_work(at_utc timestamp with time zone) RETURNS SETOF uuid" +
            " LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog" +
            " AS $function$ ";

        private const string Organizations = "SELECT ch.\"OrganizationId\"" +
            " FROM (SELECT DISTINCT c.\"OrganizationId\"" +
            " FROM identity.\"WhatsAppChannels\" c" +
            " WHERE c.\"OrganizationId\" IS NOT NULL) ch" +
            " WHERE (";

        private const string Due = "(EXISTS (SELECT 1" +
            " FROM platform.\"TenantFeatures\" tf" +
            " WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL" +
            " OR at_utc < tf.\"ExpiresAtUtc\")) AND EXISTS (SELECT 1" +
            " FROM tenant.\"WhatsAppBroadcasts\" b" +
            " WHERE b.\"TenantId\" = ch.\"OrganizationId\" AND ((b.\"Status\" = 'Sending' AND (NOT b.\"WindowFull\"" +
            " OR b.\"EffectiveSendUntilUtc\" <= at_utc) AND EXISTS (SELECT 1" +
            " FROM tenant.\"WhatsAppBroadcastRecipients\" p" +
            " WHERE p.\"TenantId\" = b.\"TenantId\" AND p.\"BroadcastId\" = b.\"Id\" AND p.\"Status\" = 'Pending'))" +
            " OR (b.\"Status\" IN ('Sending', 'Paused') AND b.\"EffectiveSendUntilUtc\" <= at_utc AND EXISTS (SELECT 1" +
            " FROM tenant.\"WhatsAppBroadcastRecipients\" r" +
            " JOIN platform.\"OutboxMessages\" m ON m.\"TenantId\" = r.\"TenantId\" AND m.\"Id\" = r.\"OutboxMessageId\"" +
            " WHERE r.\"TenantId\" = b.\"TenantId\" AND r.\"BroadcastId\" = b.\"Id\" AND r.\"ScheduleRevision\" = b.\"ScheduleRevision\" AND r.\"Status\" = 'Queued'" +
            " AND m.\"Channel\" = 'whatsapp' AND m.\"Priority\" = 1 AND m.\"LeaseId\" IS NULL))" +
            " OR (b.\"Status\" = 'Scheduled' AND (b.\"ScheduledAtUtc\" IS NULL" +
            " OR b.\"ScheduledAtUtc\" <= at_utc)))))" +
            " OR (EXISTS (SELECT 1" +
            " FROM platform.\"OutboxMessages\" m" +
            " JOIN tenant.\"WhatsAppBroadcastRecipients\" r ON r.\"TenantId\" = m.\"TenantId\" AND r.\"OutboxMessageId\" = m.\"Id\"" +
            " JOIN tenant.\"WhatsAppBroadcasts\" b ON b.\"TenantId\" = r.\"TenantId\" AND b.\"Id\" = r.\"BroadcastId\"" +
            " WHERE m.\"Priority\" = 1 AND m.\"TenantId\" = ch.\"OrganizationId\" AND m.\"Channel\" = 'whatsapp' AND m.\"Status\" IN ('Pending', 'Failed')" +
            " AND m.\"NextAttemptAtUtc\" IS NOT NULL AND m.\"LeaseId\" IS NULL AND r.\"Status\" IN ('Queued', 'Sent', 'Replied') AND (NOT EXISTS (SELECT 1" +
            " FROM platform.\"TenantFeatures\" tf" +
            " WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL" +
            " OR at_utc < tf.\"ExpiresAtUtc\"))" +
            " OR b.\"Status\" IN ('Paused', 'Cancelled')" +
            " OR EXISTS (SELECT 1" +
            " FROM tenant.\"WhatsAppBroadcasts\" bp" +
            " WHERE bp.\"TenantId\" = ch.\"OrganizationId\" AND bp.\"Status\" = 'Paused')" +
            " OR EXISTS (SELECT 1" +
            " FROM identity.\"WhatsAppChannels\" c2" +
            " WHERE c2.\"OrganizationId\" = ch.\"OrganizationId\" AND c2.\"Status\" <> 'Disconnected' AND NOT (c2.\"Status\" IN ('Connected', 'Restricted')" +
            " AND NOT c2.\"IsPermanentlyRestricted\" AND (c2.\"RestrictedUntilUtc\" IS NULL" +
            " OR c2.\"RestrictedUntilUtc\" <= at_utc)))";

        private const string LeftByAnotherNumber = " OR m.\"LastErrorCode\" = 'WhatsApp.Broadcast.ChannelBlocked'" +
            " OR NOT EXISTS (SELECT 1" +
            " FROM identity.\"WhatsAppChannels\" c3" +
            " WHERE c3.\"OrganizationId\" = ch.\"OrganizationId\" AND c3.\"Status\" <> 'Disconnected')";

        private const string End = "))))" +
            " ORDER BY ch.\"OrganizationId\" $function$;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(Definition + Organizations + Due + LeftByAnotherNumber + End);
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_broadcast_work(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_broadcast_work(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_broadcast_work(timestamp with time zone);");
        }
    }
}
