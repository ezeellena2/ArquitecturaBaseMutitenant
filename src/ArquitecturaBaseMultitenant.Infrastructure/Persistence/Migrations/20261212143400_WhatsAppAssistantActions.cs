using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppAssistantActions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // La primera versiÃ³n de los turnos tiene su cola propia y las columnas son aditivas (ADR 0060).
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<Guid>(
                name: "AssistantBurstMessageId",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AssistantBurstStartedAtUtc",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssistantBurstTraceParent",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "character varying(55)",
                maxLength: 55,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AssistantDraftActionId",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NeedsPersonReplyLimit",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WhatsAppAssistantActions",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChatId = table.Column<Guid>(type: "uuid", nullable: false),
                    TurnId = table.Column<Guid>(type: "uuid", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false),
                    Kind = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: true),
                    DefinitionId = table.Column<Guid>(type: "uuid", nullable: true),
                    Why = table.Column<byte[]>(type: "bytea", nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: true),
                    OutboxMessageId = table.Column<Guid>(type: "uuid", nullable: true),
                    QuotaPurpose = table.Column<int>(type: "integer", nullable: true),
                    QuotaWindowKey = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    QuotaSubjectHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProviderAttemptAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    QuotaReleasedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    ConsolidatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DeclinedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    SelectedButtonPosition = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppAssistantActions", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_WhatsAppAssistantActions_WhatsAppChats_TenantId_ChatId",
                        columns: x => new { x.TenantId, x.ChatId },
                        principalSchema: "tenant",
                        principalTable: "WhatsAppChats",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppAssistantActions_TenantId_ChatId_DecidedAtUtc_Id",
                schema: "tenant",
                table: "WhatsAppAssistantActions",
                columns: new[] { "TenantId", "ChatId", "DecidedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppAssistantActions_TenantId_ChatId_DefinitionId_Decli~",
                schema: "tenant",
                table: "WhatsAppAssistantActions",
                columns: new[] { "TenantId", "ChatId", "DefinitionId", "DeclinedAtUtc" },
                filter: "\"DeclinedAtUtc\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppAssistantActions_TenantId_ChatId_TurnId_Position",
                schema: "tenant",
                table: "WhatsAppAssistantActions",
                columns: new[] { "TenantId", "ChatId", "TurnId", "Position" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppAssistantActions_TenantId_DecidedAtUtc_Id",
                schema: "tenant",
                table: "WhatsAppAssistantActions",
                columns: new[] { "TenantId", "DecidedAtUtc", "Id" },
                filter: "\"Why\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppAssistantActions_TenantId_MessageId",
                schema: "tenant",
                table: "WhatsAppAssistantActions",
                columns: new[] { "TenantId", "MessageId" },
                unique: true,
                filter: "\"MessageId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppAssistantActions_TenantId_OutboxMessageId",
                schema: "tenant",
                table: "WhatsAppAssistantActions",
                columns: new[] { "TenantId", "OutboxMessageId" },
                unique: true,
                filter: "\"OutboxMessageId\" IS NOT NULL");

            migrationBuilder.EnableTenantRls("tenant", "WhatsAppAssistantActions");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."WhatsAppAssistantActions" TO mt_app;""");
            migrationBuilder.Sql("""CREATE POLICY whatsapp_assistant_retention_discovery ON tenant."WhatsAppAssistantActions" FOR SELECT TO mt_owner USING (true);""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_expired_assistant_actions(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS ( SELECT COALESCE((SELECT settings."MaxOrganizationChatRetentionDays" FROM platform."WhatsAppPlatformSettings" AS settings LIMIT 1), 3650) AS max_days ) SELECT org."Id" FROM platform."Tenants" AS org CROSS JOIN platform_limit LEFT JOIN tenant."WhatsAppOrganizationSettings" AS settings ON settings."TenantId" = org."Id" WHERE org."Kind" = 'Business' AND EXISTS ( SELECT 1 FROM tenant."WhatsAppAssistantActions" AS action WHERE action."TenantId" = org."Id" AND action."Why" IS NOT NULL AND action."DecidedAtUtc" <= at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(settings."ChatRetentionDays", 90), platform_limit.max_days))) ORDER BY org."Id" $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_expired_assistant_actions(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_expired_assistant_actions(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppChats", tenant."WhatsAppAssistantActions" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChats" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppAssistantActions" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppAssistantActions") OR EXISTS ( SELECT 1 FROM tenant."WhatsAppChats" WHERE "AssistantBurstMessageId" IS NOT NULL OR "AssistantDraftActionId" IS NOT NULL OR "NeedsPersonReplyLimit" IS NOT NULL OR "NeedsPersonReason" = 'RequestedPerson') THEN RAISE EXCEPTION 'WhatsAppAssistantActions cannot be downgraded with recorded turns or drafts'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChats" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppAssistantActions" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_expired_assistant_actions(timestamp with time zone);");
            migrationBuilder.DropTable(
                name: "WhatsAppAssistantActions",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "AssistantBurstMessageId",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "AssistantBurstStartedAtUtc",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "AssistantBurstTraceParent",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "AssistantDraftActionId",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "NeedsPersonReplyLimit",
                schema: "tenant",
                table: "WhatsAppChats");
        }
    }
}
