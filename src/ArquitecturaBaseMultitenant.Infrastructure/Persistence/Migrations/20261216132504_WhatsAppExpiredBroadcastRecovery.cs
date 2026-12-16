using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppExpiredBroadcastRecovery : Migration
    {
        // Se modifica la selección de la función existente. La reversión conserva filas, permisos y firma.
        private const string Before = "CREATE " +
            "OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_due_broadcasts(at_utc timestamp with time zone) " +
            "RETURNS SETOF uuid " +
            "LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog " +
            "AS $function$ SELECT DISTINCT ch.\"OrganizationId\" " +
            "FROM identity.\"WhatsAppChannels\" ch " +
            "WHERE ch.\"OrganizationId\" IS NOT NULL " +
            "AND ch.\"Status\" <> 'Disconnected' " +
            "AND ((EXISTS (SELECT 1 " +
            "FROM platform.\"TenantFeatures\" tf " +
            "WHERE tf.\"TenantId\" = ch.\"OrganizationId\" " +
            "AND tf.\"FeatureKey\" = 'whatsapp' " +
            "AND tf.\"Enabled\" " +
            "AND (tf.\"ExpiresAtUtc\" IS NULL " +
            "OR at_utc < tf.\"ExpiresAtUtc\")) " +
            "AND EXISTS (SELECT 1 " +
            "FROM tenant.\"WhatsAppBroadcasts\" b " +
            "WHERE b.\"TenantId\" = ch.\"OrganizationId\" " +
            "AND ((b.\"Status\" = 'Sending' " +
            "AND (NOT b.\"WindowFull\" " +
            "OR b.\"EffectiveSendUntilUtc\" <= at_utc) " +
            "AND EXISTS (SELECT 1 " +
            "FROM tenant.\"WhatsAppBroadcastRecipients\" p " +
            "WHERE p.\"TenantId\" = b.\"TenantId\" " +
            "AND p.\"BroadcastId\" = b.\"Id\" " +
            "AND p.\"Status\" = 'Pending')) ";

        private const string Expired = "OR (b.\"Status\" IN ('Sending', 'Paused') " +
            "AND b.\"EffectiveSendUntilUtc\" <= at_utc " +
            "AND EXISTS (SELECT 1 " +
            "FROM tenant.\"WhatsAppBroadcastRecipients\" r " +
            "JOIN platform.\"OutboxMessages\" m ON m.\"TenantId\" = r.\"TenantId\" " +
            "AND m.\"Id\" = r.\"OutboxMessageId\" " +
            "WHERE r.\"TenantId\" = b.\"TenantId\" " +
            "AND r.\"BroadcastId\" = b.\"Id\" " +
            "AND r.\"ScheduleRevision\" = b.\"ScheduleRevision\" " +
            "AND r.\"Status\" = 'Queued' " +
            "AND m.\"Channel\" = 'whatsapp' " +
            "AND m.\"Priority\" = 1 " +
            "AND m.\"LeaseId\" IS NULL)) ";

        private const string After = "OR (b.\"Status\" = 'Scheduled' " +
            "AND (b.\"ScheduledAtUtc\" IS NULL " +
            "OR b.\"ScheduledAtUtc\" <= at_utc))))) " +
            "OR (EXISTS (SELECT 1 " +
            "FROM platform.\"OutboxMessages\" m " +
            "JOIN tenant.\"WhatsAppBroadcastRecipients\" r ON r.\"TenantId\" = m.\"TenantId\" " +
            "AND r.\"OutboxMessageId\" = m.\"Id\" " +
            "JOIN tenant.\"WhatsAppBroadcasts\" b ON b.\"TenantId\" = r.\"TenantId\" " +
            "AND b.\"Id\" = r.\"BroadcastId\" " +
            "WHERE m.\"Priority\" = 1 " +
            "AND m.\"TenantId\" = ch.\"OrganizationId\" " +
            "AND m.\"Channel\" = 'whatsapp' " +
            "AND m.\"Status\" IN ('Pending', 'Failed') " +
            "AND m.\"NextAttemptAtUtc\" IS NOT NULL " +
            "AND m.\"LeaseId\" IS NULL " +
            "AND r.\"Status\" IN ('Queued', 'Sent', 'Replied') " +
            "AND (NOT EXISTS (SELECT 1 " +
            "FROM platform.\"TenantFeatures\" tf " +
            "WHERE tf.\"TenantId\" = ch.\"OrganizationId\" " +
            "AND tf.\"FeatureKey\" = 'whatsapp' " +
            "AND tf.\"Enabled\" " +
            "AND (tf.\"ExpiresAtUtc\" IS NULL " +
            "OR at_utc < tf.\"ExpiresAtUtc\")) " +
            "OR b.\"Status\" IN ('Paused', 'Cancelled') " +
            "OR EXISTS (SELECT 1 " +
            "FROM tenant.\"WhatsAppBroadcasts\" bp " +
            "WHERE bp.\"TenantId\" = ch.\"OrganizationId\" " +
            "AND bp.\"Status\" = 'Paused') " +
            "OR EXISTS (SELECT 1 " +
            "FROM identity.\"WhatsAppChannels\" c2 " +
            "WHERE c2.\"OrganizationId\" = ch.\"OrganizationId\" " +
            "AND c2.\"Status\" <> 'Disconnected' " +
            "AND NOT (c2.\"Status\" IN ('Connected', 'Restricted') " +
            "AND NOT c2.\"IsPermanentlyRestricted\" " +
            "AND (c2.\"RestrictedUntilUtc\" IS NULL " +
            "OR c2.\"RestrictedUntilUtc\" <= at_utc))))))) " +
            "ORDER BY ch.\"OrganizationId\" $function$;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(Before + Expired + After);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(Before + After);
        }
    }
}
