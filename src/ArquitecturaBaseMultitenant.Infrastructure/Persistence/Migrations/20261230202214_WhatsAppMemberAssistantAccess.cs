using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppMemberAssistantAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // La tabla de vínculos ya recibe mensajes. Una interrupción permite repetir todo el prefijo.
            migrationBuilder.Sql("""SET lock_timeout = '5s';""", suppressTransaction: true);
            migrationBuilder.Sql("""ALTER TABLE engagement."WhatsAppConversationLinks" ADD COLUMN IF NOT EXISTS "AssistantAllowedAtUtc" timestamp with time zone;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS engagement."IX_WhatsAppConversationLinks_BusinessTenantId_AccountId";""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY "IX_WhatsAppConversationLinks_BusinessTenantId_AccountId" ON engagement."WhatsAppConversationLinks" ("BusinessTenantId", "AccountId") WHERE "AssistantAllowedAtUtc" IS NOT NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("RESET lock_timeout;", suppressTransaction: true);
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            migrationBuilder.AddColumn<bool>(
                name: "EmployeeWhatsAppEnabled",
                schema: "tenant",
                table: "AssistantOrganizationSettings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "WhatsAppMemberAssistantAccesses",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    ModifiedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<Guid>(type: "uuid", nullable: true),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    PeriodId = table.Column<Guid>(type: "uuid", nullable: false),
                    PhoneId = table.Column<Guid>(type: "uuid", nullable: false),
                    Ending = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    AllowedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    NoticeVersion = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppMemberAssistantAccesses", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_WhatsAppMemberAssistantAccesses_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.EnableTenantRls("tenant", "WhatsAppMemberAssistantAccesses");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."WhatsAppMemberAssistantAccesses" TO mt_app;""");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppMemberAssistantAccesses_TenantId_UserId_PhoneId",
                schema: "tenant",
                table: "WhatsAppMemberAssistantAccesses",
                columns: new[] { "TenantId", "UserId", "PhoneId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppMemberAssistantAccesses", engagement."WhatsAppConversationLinks", tenant."AssistantOrganizationSettings" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppMemberAssistantAccesses" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE engagement."WhatsAppConversationLinks" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AssistantOrganizationSettings" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM tenant."WhatsAppMemberAssistantAccesses") OR EXISTS (SELECT FROM engagement."WhatsAppConversationLinks" WHERE "AssistantAllowedAtUtc" IS NOT NULL) OR EXISTS (SELECT FROM tenant."AssistantOrganizationSettings" WHERE "EmployeeWhatsAppEnabled") THEN RAISE EXCEPTION 'Cannot remove employee WhatsApp permissions'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppMemberAssistantAccesses" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE engagement."WhatsAppConversationLinks" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."AssistantOrganizationSettings" FORCE ROW LEVEL SECURITY;""");

            migrationBuilder.DropTable(
                name: "WhatsAppMemberAssistantAccesses",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "AssistantAllowedAtUtc",
                schema: "engagement",
                table: "WhatsAppConversationLinks");

            migrationBuilder.DropColumn(
                name: "EmployeeWhatsAppEnabled",
                schema: "tenant",
                table: "AssistantOrganizationSettings");
        }
    }
}
