using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddWhatsAppChannelHealthAndBroadcastPause : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<bool>(
                name: "IsPermanentlyRestricted",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "QualityFlagged",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "QualityRating",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.AddColumn<DateTime>(
                name: "RestrictedUntilUtc",
                schema: "identity",
                table: "WhatsAppChannels",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PausedAtUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PausedChannelId",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PausedReason",
                schema: "tenant",
                table: "WhatsAppBroadcasts",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE identity."WhatsAppChannels" IN ACCESS EXCLUSIVE MODE; LOCK TABLE tenant."WhatsAppBroadcasts" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."WhatsAppBroadcasts" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM identity."WhatsAppChannels" WHERE "Status" IN ('ReconnectRequired', 'Restricted') OR "QualityRating" <> 'Unknown' OR "QualityFlagged" OR "IsPermanentlyRestricted" OR "RestrictedUntilUtc" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppBroadcasts" WHERE "Status" = 'Paused' OR "PausedChannelId" IS NOT NULL OR "PausedReason" IS NOT NULL OR "PausedAtUtc" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsApp channel health or paused broadcast data cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE tenant."WhatsAppBroadcasts" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.DropColumn(
                name: "IsPermanentlyRestricted",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "QualityFlagged",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "QualityRating",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "RestrictedUntilUtc",
                schema: "identity",
                table: "WhatsAppChannels");

            migrationBuilder.DropColumn(
                name: "PausedAtUtc",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "PausedChannelId",
                schema: "tenant",
                table: "WhatsAppBroadcasts");

            migrationBuilder.DropColumn(
                name: "PausedReason",
                schema: "tenant",
                table: "WhatsAppBroadcasts");
        }
    }
}
