using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskIncidentDispatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<DateTime>(
                name: "ReopenStartedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreationStartedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AttemptId",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ClaimedUntilUtc",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CommentStartedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "JiraId",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastRepeatedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastResolutionAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PendingMessageId",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UnverifiedSinceUtc",
                schema: "platform",
                table: "HelpdeskIncidents",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."HelpdeskIncidents" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM platform."HelpdeskIncidents" WHERE "JiraId" IS NOT NULL OR "ReopenStartedAtUtc" IS NOT NULL OR "AttemptId" IS NOT NULL OR "CreationStartedAtUtc" IS NOT NULL OR "PendingMessageId" IS NOT NULL OR "LastRepeatedAtUtc" IS NOT NULL OR "LastResolutionAtUtc" IS NOT NULL OR "UnverifiedSinceUtc" IS NOT NULL) THEN RAISE EXCEPTION 'Cannot remove helpdesk incident dispatch data'; END IF; END $$;""");

            migrationBuilder.DropColumn(
                name: "ReopenStartedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents");

            migrationBuilder.DropColumn(
                name: "CreationStartedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents");

            migrationBuilder.DropColumn(
                name: "AttemptId",
                schema: "platform",
                table: "HelpdeskIncidents");

            migrationBuilder.DropColumn(
                name: "ClaimedUntilUtc",
                schema: "platform",
                table: "HelpdeskIncidents");

            migrationBuilder.DropColumn(
                name: "CommentStartedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents");

            migrationBuilder.DropColumn(
                name: "JiraId",
                schema: "platform",
                table: "HelpdeskIncidents");

            migrationBuilder.DropColumn(
                name: "LastRepeatedAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents");

            migrationBuilder.DropColumn(
                name: "LastResolutionAtUtc",
                schema: "platform",
                table: "HelpdeskIncidents");

            migrationBuilder.DropColumn(
                name: "PendingMessageId",
                schema: "platform",
                table: "HelpdeskIncidents");

            migrationBuilder.DropColumn(
                name: "UnverifiedSinceUtc",
                schema: "platform",
                table: "HelpdeskIncidents");
        }
    }
}
