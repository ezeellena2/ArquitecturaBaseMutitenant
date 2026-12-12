using System;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppAssistant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // ExcepciÃ³n E23 de la ADR 0060: se incorpora el modo en el mismo corte, anterior al primer despliegue.
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            migrationBuilder.AddColumn<string>(
                name: "AttentionMode",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "character varying(60)",
                maxLength: 60,
                nullable: false,
                defaultValue: "Person");

            migrationBuilder.AddColumn<DateTime>(
                name: "NeedsPersonAtUtc",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NeedsPersonReason",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "Pinned",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "ResolvedAtUtc",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "TurnDueAtUtc",
                schema: "tenant",
                table: "WhatsAppChats",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WhatsAppChatModeChanges",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChatId = table.Column<Guid>(type: "uuid", nullable: false),
                    PreviousMode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Mode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Reason = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ChangedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                    ChangedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppChatModeChanges", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_WhatsAppChatModeChanges_WhatsAppChats_TenantId_ChatId",
                        columns: x => new { x.TenantId, x.ChatId },
                        principalSchema: "tenant",
                        principalTable: "WhatsAppChats",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WhatsAppInboxAttention",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    Inbox = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    Mode = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    ReturnRule = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    IdleMinutes = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppInboxAttention", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_WhatsAppInboxAttention_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppChatModeChanges_Chat",
                schema: "tenant",
                table: "WhatsAppChatModeChanges",
                columns: new[] { "TenantId", "ChatId", "ChangedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppChatModeChanges_Retention",
                schema: "tenant",
                table: "WhatsAppChatModeChanges",
                columns: new[] { "TenantId", "ChangedAtUtc", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppChatModeChanges_TenantId_ChangedByUserId",
                schema: "tenant",
                table: "WhatsAppChatModeChanges",
                columns: new[] { "TenantId", "ChangedByUserId" },
                filter: "\"ChangedByUserId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppInboxAttention_TenantId_Inbox",
                schema: "tenant",
                table: "WhatsAppInboxAttention",
                columns: new[] { "TenantId", "Inbox" },
                unique: true);

            migrationBuilder.EnableTenantRls("tenant", "WhatsAppInboxAttention");
            migrationBuilder.EnableTenantRls("tenant", "WhatsAppChatModeChanges");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."WhatsAppInboxAttention", tenant."WhatsAppChatModeChanges" TO mt_app;""");
            migrationBuilder.Sql("""CREATE POLICY whatsapp_chat_mode_retention_discovery ON tenant."WhatsAppChatModeChanges" FOR SELECT TO mt_owner USING (true);""");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS (SELECT COALESCE((SELECT ps."MaxOrganizationChatRetentionDays" FROM platform."WhatsAppPlatformSettings" ps LIMIT 1), 3650) AS max_days), org_cutoffs AS (SELECT t."Id" AS tenant_id, at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(os."ChatRetentionDays", 90), pl.max_days)) AS before_utc FROM platform."Tenants" t CROSS JOIN platform_limit pl LEFT JOIN tenant."WhatsAppOrganizationSettings" os ON os."TenantId" = t."Id" WHERE t."Kind" = 'Business') SELECT DISTINCT oc.tenant_id FROM org_cutoffs oc WHERE EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" m WHERE m."TenantId" = oc.tenant_id AND (m."Text" IS NOT NULL OR m."AuthorName" IS NOT NULL) AND m."CreatedAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChats" c WHERE c."TenantId" = oc.tenant_id AND c."LastMessagePreview" IS NOT NULL AND c."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppConversationLinks" l WHERE l."BusinessTenantId" = oc.tenant_id AND (l."LastMessagePreview" IS NOT NULL OR l."LastFormName" IS NOT NULL) AND l."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppLinkedMessages" lm WHERE lm."BusinessTenantId" = oc.tenant_id AND (lm."Text" IS NOT NULL OR lm."FormCard" IS NOT NULL) AND lm."CreatedAtUtc" <= oc.before_utc) OR EXISTS ( SELECT 1 FROM tenant."WhatsAppChatFiles" f WHERE f."TenantId" = oc.tenant_id AND f."CreatedAtUtc" <= oc.before_utc ) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChatModeChanges" h WHERE h."TenantId" = oc.tenant_id AND h."ChangedAtUtc" <= oc.before_utc) ORDER BY oc.tenant_id $function$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppChatModeChanges", tenant."WhatsAppChats", tenant."WhatsAppInboxAttention" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatModeChanges" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChats" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppInboxAttention" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppChatModeChanges") OR EXISTS (SELECT 1 FROM tenant."WhatsAppInboxAttention") OR EXISTS (SELECT 1 FROM tenant."WhatsAppChats" WHERE "AttentionMode" <> 'Person' OR "Pinned" OR "NeedsPersonAtUtc" IS NOT NULL OR "NeedsPersonReason" IS NOT NULL OR "ResolvedAtUtc" IS NOT NULL OR "TurnDueAtUtc" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsAppAssistant cannot be reverted with saved attention state'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatModeChanges" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChats" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppInboxAttention" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS (SELECT COALESCE((SELECT ps."MaxOrganizationChatRetentionDays" FROM platform."WhatsAppPlatformSettings" ps LIMIT 1), 3650) AS max_days), org_cutoffs AS (SELECT t."Id" AS tenant_id, at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(os."ChatRetentionDays", 90), pl.max_days)) AS before_utc FROM platform."Tenants" t CROSS JOIN platform_limit pl LEFT JOIN tenant."WhatsAppOrganizationSettings" os ON os."TenantId" = t."Id" WHERE t."Kind" = 'Business') SELECT DISTINCT oc.tenant_id FROM org_cutoffs oc WHERE EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" m WHERE m."TenantId" = oc.tenant_id AND (m."Text" IS NOT NULL OR m."AuthorName" IS NOT NULL) AND m."CreatedAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChats" c WHERE c."TenantId" = oc.tenant_id AND c."LastMessagePreview" IS NOT NULL AND c."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppConversationLinks" l WHERE l."BusinessTenantId" = oc.tenant_id AND (l."LastMessagePreview" IS NOT NULL OR l."LastFormName" IS NOT NULL) AND l."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppLinkedMessages" lm WHERE lm."BusinessTenantId" = oc.tenant_id AND (lm."Text" IS NOT NULL OR lm."FormCard" IS NOT NULL) AND lm."CreatedAtUtc" <= oc.before_utc) OR EXISTS ( SELECT 1 FROM tenant."WhatsAppChatFiles" f WHERE f."TenantId" = oc.tenant_id AND f."CreatedAtUtc" <= oc.before_utc ) ORDER BY oc.tenant_id $function$;""");

            migrationBuilder.DropTable(
                name: "WhatsAppChatModeChanges",
                schema: "tenant");

            migrationBuilder.DropTable(
                name: "WhatsAppInboxAttention",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "AttentionMode",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "NeedsPersonAtUtc",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "NeedsPersonReason",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "Pinned",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "ResolvedAtUtc",
                schema: "tenant",
                table: "WhatsAppChats");

            migrationBuilder.DropColumn(
                name: "TurnDueAtUtc",
                schema: "tenant",
                table: "WhatsAppChats");
        }
    }
}
