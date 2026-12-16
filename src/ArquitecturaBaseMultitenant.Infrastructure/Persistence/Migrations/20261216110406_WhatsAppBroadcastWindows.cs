using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppBroadcastWindows : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateTime>(
                name: "EffectiveSendUntilUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PausedChannelReason",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScheduleRevision",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "SendUntilUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "WindowFull",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "WindowStartUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "QueuedAtUtc",
                schema: "tenant",
                table: "WhatsAppBroadcastRecipients",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ScheduleRevision",
                schema: "tenant",
                table: "WhatsAppBroadcastRecipients",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.Sql("CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_due_broadcasts(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT ch.\"OrganizationId\" FROM identity.\"WhatsAppChannels\" ch WHERE ch.\"OrganizationId\" IS NOT NULL AND ch.\"Status\" <> 'Disconnected' AND ((EXISTS (SELECT 1 FROM platform.\"TenantFeatures\" tf WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL OR at_utc < tf.\"ExpiresAtUtc\")) AND EXISTS (SELECT 1 FROM tenant.\"WhatsAppBroadcasts\" b WHERE b.\"TenantId\" = ch.\"OrganizationId\" AND (b.\"Status\" = 'Sending' OR (b.\"Status\" = 'Scheduled' AND (b.\"ScheduledAtUtc\" IS NULL OR b.\"ScheduledAtUtc\" <= at_utc))))) OR (EXISTS (SELECT 1 FROM platform.\"OutboxMessages\" m JOIN tenant.\"WhatsAppBroadcastRecipients\" r ON r.\"TenantId\" = m.\"TenantId\" AND r.\"OutboxMessageId\" = m.\"Id\" JOIN tenant.\"WhatsAppBroadcasts\" b ON b.\"TenantId\" = r.\"TenantId\" AND b.\"Id\" = r.\"BroadcastId\" WHERE m.\"Priority\" = 1 AND m.\"TenantId\" = ch.\"OrganizationId\" AND m.\"Channel\" = 'whatsapp' AND m.\"Status\" IN ('Pending', 'Failed') AND m.\"NextAttemptAtUtc\" IS NOT NULL AND m.\"LeaseId\" IS NULL AND r.\"Status\" IN ('Queued', 'Sent', 'Replied') AND (NOT EXISTS (SELECT 1 FROM platform.\"TenantFeatures\" tf WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL OR at_utc < tf.\"ExpiresAtUtc\")) OR b.\"Status\" IN ('Paused', 'Cancelled') OR EXISTS (SELECT 1 FROM tenant.\"WhatsAppBroadcasts\" bp WHERE bp.\"TenantId\" = ch.\"OrganizationId\" AND bp.\"Status\" = 'Paused') OR EXISTS (SELECT 1 FROM identity.\"WhatsAppChannels\" c2 WHERE c2.\"OrganizationId\" = ch.\"OrganizationId\" AND c2.\"Status\" <> 'Disconnected' AND NOT (c2.\"Status\" IN ('Connected', 'Restricted') AND NOT c2.\"IsPermanentlyRestricted\" AND (c2.\"RestrictedUntilUtc\" IS NULL OR c2.\"RestrictedUntilUtc\" <= at_utc))))))) ORDER BY ch.\"OrganizationId\" $function$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppBroadcasts", tenant."WhatsAppBroadcastRecipients" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppBroadcasts" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppBroadcastRecipients" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM tenant."WhatsAppBroadcasts" WHERE "ScheduleRevision" <> 0 OR "WindowStartUtc" IS NOT NULL OR "SendUntilUtc" IS NOT NULL OR "EffectiveSendUntilUtc" IS NOT NULL OR "PausedChannelReason" IS NOT NULL OR "WindowFull" OR "PausedReason" = 'WindowExpired') OR EXISTS (SELECT FROM tenant."WhatsAppBroadcastRecipients" WHERE "ScheduleRevision" <> 0 OR "QueuedAtUtc" IS NOT NULL OR "Status" = 'Queued') THEN RAISE EXCEPTION 'Broadcast windows cannot be represented by the previous schema.'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppBroadcastRecipients" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppBroadcasts" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_due_broadcasts(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT DISTINCT ch.\"OrganizationId\" FROM identity.\"WhatsAppChannels\" ch WHERE ch.\"OrganizationId\" IS NOT NULL AND ch.\"Status\" <> 'Disconnected' AND ((EXISTS (SELECT 1 FROM platform.\"TenantFeatures\" tf WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL OR at_utc < tf.\"ExpiresAtUtc\")) AND EXISTS (SELECT 1 FROM tenant.\"WhatsAppBroadcasts\" b WHERE b.\"TenantId\" = ch.\"OrganizationId\" AND (b.\"Status\" = 'Sending' OR (b.\"Status\" = 'Scheduled' AND (b.\"ScheduledAtUtc\" IS NULL OR b.\"ScheduledAtUtc\" <= at_utc))))) OR (EXISTS (SELECT 1 FROM platform.\"OutboxMessages\" m JOIN tenant.\"WhatsAppBroadcastRecipients\" r ON r.\"TenantId\" = m.\"TenantId\" AND r.\"OutboxMessageId\" = m.\"Id\" JOIN tenant.\"WhatsAppBroadcasts\" b ON b.\"TenantId\" = r.\"TenantId\" AND b.\"Id\" = r.\"BroadcastId\" WHERE m.\"Priority\" = 1 AND m.\"TenantId\" = ch.\"OrganizationId\" AND m.\"Channel\" = 'whatsapp' AND m.\"Status\" IN ('Pending', 'Failed') AND m.\"NextAttemptAtUtc\" IS NOT NULL AND m.\"LeaseId\" IS NULL AND r.\"Status\" IN ('Sent', 'Replied') AND (NOT EXISTS (SELECT 1 FROM platform.\"TenantFeatures\" tf WHERE tf.\"TenantId\" = ch.\"OrganizationId\" AND tf.\"FeatureKey\" = 'whatsapp' AND tf.\"Enabled\" AND (tf.\"ExpiresAtUtc\" IS NULL OR at_utc < tf.\"ExpiresAtUtc\")) OR b.\"Status\" IN ('Paused', 'Cancelled') OR EXISTS (SELECT 1 FROM tenant.\"WhatsAppBroadcasts\" bp WHERE bp.\"TenantId\" = ch.\"OrganizationId\" AND bp.\"Status\" = 'Paused') OR EXISTS (SELECT 1 FROM identity.\"WhatsAppChannels\" c2 WHERE c2.\"OrganizationId\" = ch.\"OrganizationId\" AND c2.\"Status\" <> 'Disconnected' AND NOT (c2.\"Status\" IN ('Connected', 'Restricted') AND NOT c2.\"IsPermanentlyRestricted\" AND (c2.\"RestrictedUntilUtc\" IS NULL OR c2.\"RestrictedUntilUtc\" <= at_utc))))))) ORDER BY ch.\"OrganizationId\" $function$;");

            migrationBuilder.DropColumn(
                name: "EffectiveSendUntilUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "PausedChannelReason",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "ScheduleRevision",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "SendUntilUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "WindowFull",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "WindowStartUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "QueuedAtUtc",
                schema: "tenant",
                table: "WhatsAppBroadcastRecipients");

            migrationBuilder.DropColumn(
                name: "ScheduleRevision",
                schema: "tenant",
                table: "WhatsAppBroadcastRecipients");
        }
    }
}
