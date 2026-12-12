using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ConversationTopicAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedBy",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ModifiedAtUtc",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ModifiedBy",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAtUtc",
                schema: "tenant",
                table: "FormMissingTopics",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedBy",
                schema: "tenant",
                table: "FormMissingTopics",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ModifiedAtUtc",
                schema: "tenant",
                table: "FormMissingTopics",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ModifiedBy",
                schema: "tenant",
                table: "FormMissingTopics",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics");

            migrationBuilder.DropColumn(
                name: "ModifiedAtUtc",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics");

            migrationBuilder.DropColumn(
                name: "ModifiedBy",
                schema: "tenant",
                table: "WhatsAppUnansweredTopics");

            migrationBuilder.DropColumn(
                name: "CreatedAtUtc",
                schema: "tenant",
                table: "FormMissingTopics");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                schema: "tenant",
                table: "FormMissingTopics");

            migrationBuilder.DropColumn(
                name: "ModifiedAtUtc",
                schema: "tenant",
                table: "FormMissingTopics");

            migrationBuilder.DropColumn(
                name: "ModifiedBy",
                schema: "tenant",
                table: "FormMissingTopics");
        }
    }
}
