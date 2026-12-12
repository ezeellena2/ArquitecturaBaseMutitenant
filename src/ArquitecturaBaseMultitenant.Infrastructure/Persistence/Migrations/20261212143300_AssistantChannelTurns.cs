using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AssistantChannelTurns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Excepción E23 de la ADR 0060: las columnas de canal salen antes del primer despliegue.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerUserId",
                schema: "platform",
                table: "AssistantTurnWorks",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "ChannelConversationId",
                schema: "platform",
                table: "AssistantTurnWorks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ChannelId",
                schema: "platform",
                table: "AssistantTurnWorks",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "UserId",
                schema: "platform",
                table: "AssistantFinancialOperations",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "ChannelConversationId",
                schema: "platform",
                table: "AssistantFinancialOperations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ChannelId",
                schema: "platform",
                table: "AssistantFinancialOperations",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""ALTER TABLE platform."AssistantTurnWorks" ADD CONSTRAINT "CK_AssistantTurnWorks_ChannelBinding" CHECK (("OwnerUserId" IS NOT NULL AND "ChannelId" IS NULL AND "ChannelConversationId" IS NULL) OR ("OwnerUserId" IS NULL AND "ChannelId" IS NOT NULL AND "ChannelConversationId" IS NOT NULL AND "ScopeTenantId" IS NOT NULL AND "Access" = 'Business')) NOT VALID;""");

            migrationBuilder.Sql("""ALTER TABLE platform."AssistantFinancialOperations" ADD CONSTRAINT "CK_AssistantFinancialOperations_ChannelBinding" CHECK (("UserId" IS NOT NULL AND "ChannelId" IS NULL AND "ChannelConversationId" IS NULL) OR ("UserId" IS NULL AND "ChannelId" IS NOT NULL AND "ChannelConversationId" IS NOT NULL AND "ScopeTenantId" IS NOT NULL AND "Access" = 'Business')) NOT VALID;""");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE platform."AssistantTurnWorks", platform."AssistantFinancialOperations" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM platform."AssistantTurnWorks" WHERE "ChannelId" IS NOT NULL) OR EXISTS (SELECT 1 FROM platform."AssistantFinancialOperations" WHERE "ChannelId" IS NOT NULL) THEN RAISE EXCEPTION 'AssistantChannelTurns cannot be reverted after channel turns have been saved'; END IF; END $$;""");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssistantTurnWorks_ChannelBinding",
                schema: "platform",
                table: "AssistantTurnWorks");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AssistantFinancialOperations_ChannelBinding",
                schema: "platform",
                table: "AssistantFinancialOperations");

            migrationBuilder.DropColumn(
                name: "ChannelConversationId",
                schema: "platform",
                table: "AssistantTurnWorks");

            migrationBuilder.DropColumn(
                name: "ChannelId",
                schema: "platform",
                table: "AssistantTurnWorks");

            migrationBuilder.DropColumn(
                name: "ChannelConversationId",
                schema: "platform",
                table: "AssistantFinancialOperations");

            migrationBuilder.DropColumn(
                name: "ChannelId",
                schema: "platform",
                table: "AssistantFinancialOperations");

            migrationBuilder.AlterColumn<Guid>(
                name: "OwnerUserId",
                schema: "platform",
                table: "AssistantTurnWorks",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "UserId",
                schema: "platform",
                table: "AssistantFinancialOperations",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
