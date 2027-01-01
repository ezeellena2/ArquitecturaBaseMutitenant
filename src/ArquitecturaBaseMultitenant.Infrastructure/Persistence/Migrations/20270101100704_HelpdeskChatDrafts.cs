using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class HelpdeskChatDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.DropCheckConstraint(
                name: "CK_HelpdeskRequests_Private",
                schema: "tenant",
                table: "HelpdeskRequests");

            migrationBuilder.CreateTable(
                name: "HelpdeskChatDrafts",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ChatId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ProtectedDraft = table.Column<string>(type: "text", nullable: true),
                    IsVerification = table.Column<bool>(type: "boolean", nullable: false),
                    CompletedDraftId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExpiresAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HelpdeskChatDrafts", x => x.Id);
                });

            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequests" ADD CONSTRAINT "CK_HelpdeskRequests_Private" CHECK ("Visibility" <> 'Private' OR "Origin" IN ('Web', 'WhatsApp')) NOT VALID;""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform."HelpdeskChatDrafts" TO mt_app;""");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskChatDrafts_ChatId",
                schema: "platform",
                table: "HelpdeskChatDrafts",
                column: "ChatId",
                unique: true,
                filter: "\"ProtectedDraft\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskChatDrafts_ExpiresAtUtc_Id",
                schema: "platform",
                table: "HelpdeskChatDrafts",
                columns: new[] { "ExpiresAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_HelpdeskChatDrafts_UserId",
                schema: "platform",
                table: "HelpdeskChatDrafts",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE platform."HelpdeskChatDrafts", tenant."HelpdeskRequests" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequests" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM platform."HelpdeskChatDrafts") OR EXISTS (SELECT FROM tenant."HelpdeskRequests" WHERE "Visibility" = 'Private' AND "Origin" <> 'Web') THEN RAISE EXCEPTION 'Cannot remove helpdesk chat data'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequests" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "HelpdeskChatDrafts",
                schema: "platform");

            migrationBuilder.DropCheckConstraint(
                name: "CK_HelpdeskRequests_Private",
                schema: "tenant",
                table: "HelpdeskRequests");

            migrationBuilder.Sql("""ALTER TABLE tenant."HelpdeskRequests" ADD CONSTRAINT "CK_HelpdeskRequests_Private" CHECK ("Visibility" <> 'Private' OR "Origin" = 'Web') NOT VALID;""");
        }
    }
}
