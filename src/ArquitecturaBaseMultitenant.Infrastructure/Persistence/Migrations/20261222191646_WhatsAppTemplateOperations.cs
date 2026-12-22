using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppTemplateOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AddColumn<Guid>(
                name: "OperationId",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "RemovalRequestedAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReviewReason",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceChannelId",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceOrganizationId",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "SourceTemplateId",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "SourceVersion",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "StartedAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SubmittedAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE identity."WhatsAppTemplateStates" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $rollback$ BEGIN IF EXISTS (SELECT 1 FROM identity."WhatsAppTemplateStates" WHERE "OperationId" IS NOT NULL OR "SourceTemplateId" IS NOT NULL OR "ReviewReason" IS NOT NULL OR "RemovalRequestedAtUtc" IS NOT NULL OR "SubmittedAtUtc" IS NOT NULL OR "SourceOrganizationId" IS NOT NULL OR "StartedAtUtc" IS NOT NULL OR "SourceVersion" IS NOT NULL OR "SourceChannelId" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsAppTemplateOperations cannot be reverted with template operations'; END IF; END; $rollback$;""");

            migrationBuilder.DropColumn(
                name: "OperationId",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "RemovalRequestedAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "ReviewReason",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "SourceChannelId",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "SourceOrganizationId",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "SourceTemplateId",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "SourceVersion",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "StartedAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates");

            migrationBuilder.DropColumn(
                name: "SubmittedAtUtc",
                schema: "identity",
                table: "WhatsAppTemplateStates");
        }
    }
}
