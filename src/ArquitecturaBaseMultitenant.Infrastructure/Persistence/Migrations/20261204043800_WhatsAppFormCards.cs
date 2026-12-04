using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// E14 (B10, §3, K1 y ADR 0065): referencia al último mensaje de formulario en <c>tenant."WhatsAppChats"</c>
    /// (<c>LastFormMessageId</c>, con estado derivado al leer), nombre del último formulario respondido en
    /// <c>engagement."WhatsAppConversationLinks"</c> (<c>LastFormName</c>) y tarjeta cifrada en <c>bytea</c> en
    /// <c>engagement."WhatsAppLinkedMessages"</c> (<c>FormCard</c>, con <c>WhatsAppChatContentConverter.Linked</c>).
    /// </summary>
    public partial class WhatsAppFormCards : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<Guid>(
                name: "LastFormMessageId",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastFormName",
                schema: "engagement",
                table: "WhatsAppConversationLinks",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "FormCard",
                schema: "engagement",
                table: "WhatsAppLinkedMessages",
                type: "bytea",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppChats" IN ACCESS EXCLUSIVE MODE; LOCK TABLE tenant."WhatsAppChatMessages" IN ACCESS EXCLUSIVE MODE; LOCK TABLE engagement."WhatsAppConversationLinks" IN ACCESS EXCLUSIVE MODE; LOCK TABLE engagement."WhatsAppLinkedMessages" IN ACCESS EXCLUSIVE MODE; ALTER TABLE tenant."WhatsAppChats" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChatMessages" NO FORCE ROW LEVEL SECURITY; ALTER TABLE engagement."WhatsAppConversationLinks" NO FORCE ROW LEVEL SECURITY; ALTER TABLE engagement."WhatsAppLinkedMessages" NO FORCE ROW LEVEL SECURITY; DO $$ BEGIN IF EXISTS (SELECT 1 FROM engagement."WhatsAppLinkedMessages" WHERE "FormCard" IS NOT NULL) OR EXISTS (SELECT 1 FROM engagement."WhatsAppConversationLinks" WHERE "LastFormName" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChats" c JOIN tenant."WhatsAppChatMessages" m ON m."TenantId" = c."TenantId" AND m."Id" = c."LastFormMessageId") THEN RAISE EXCEPTION 'WhatsApp form cards or linked form summaries cannot be represented by the previous schema.'; END IF; END $$; ALTER TABLE engagement."WhatsAppLinkedMessages" FORCE ROW LEVEL SECURITY; ALTER TABLE engagement."WhatsAppConversationLinks" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChatMessages" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChats" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropColumn(
                name: "LastFormMessageId",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "LastFormName",
                schema: "engagement",
                table: "WhatsAppConversationLinks");

            migrationBuilder.DropColumn(
                name: "FormCard",
                schema: "engagement",
                table: "WhatsAppLinkedMessages");
        }
    }
}
