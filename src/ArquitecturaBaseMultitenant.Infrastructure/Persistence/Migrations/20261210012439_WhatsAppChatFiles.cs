using System;
using Microsoft.EntityFrameworkCore.Migrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Rls;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppChatFiles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");

            // ADR 0060: las tablas nuevas y los metadatos anulables son aditivos. La versión anterior
            // conserva la presentación por tipo (D7) y la nueva lee los mensajes anteriores sin metadatos.
            migrationBuilder.AddColumn<string>(
                name: "EncryptedFileName",
                schema: "identity",
                table: "WhatsAppMessages",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MediaId",
                schema: "identity",
                table: "WhatsAppMessages",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MediaMimeType",
                schema: "identity",
                table: "WhatsAppMessages",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MediaSha256",
                schema: "identity",
                table: "WhatsAppMessages",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PlatformWhatsAppChatFiles",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ChatId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: true),
                    MetaMediaId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    MediaType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DeclaredFileName = table.Column<byte[]>(type: "bytea", nullable: true),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformWhatsAppChatFiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlatformWhatsAppChatFiles_PlatformStoredFiles_FileId",
                        column: x => x.FileId,
                        principalSchema: "platform",
                        principalTable: "PlatformStoredFiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformWhatsAppChatFiles_PlatformWhatsAppChatMessages_Mess~",
                        column: x => x.MessageId,
                        principalSchema: "platform",
                        principalTable: "PlatformWhatsAppChatMessages",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PlatformWhatsAppChatFiles_PlatformWhatsAppChats_ChatId",
                        column: x => x.ChatId,
                        principalSchema: "platform",
                        principalTable: "PlatformWhatsAppChats",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "WhatsAppChatFiles",
                schema: "tenant",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ChatId = table.Column<Guid>(type: "uuid", nullable: false),
                    MessageId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FileId = table.Column<Guid>(type: "uuid", nullable: true),
                    MetaMediaId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    MediaType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    DeclaredFileName = table.Column<byte[]>(type: "bytea", nullable: true),
                    State = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppChatFiles", x => new { x.TenantId, x.Id });
                    table.ForeignKey(
                        name: "FK_WhatsAppChatFiles_StoredFiles_TenantId_FileId",
                        columns: x => new { x.TenantId, x.FileId },
                        principalSchema: "tenant",
                        principalTable: "StoredFiles",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WhatsAppChatFiles_Tenants_TenantId",
                        column: x => x.TenantId,
                        principalSchema: "platform",
                        principalTable: "Tenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WhatsAppChatFiles_WhatsAppChatMessages_TenantId_MessageId",
                        columns: x => new { x.TenantId, x.MessageId },
                        principalSchema: "tenant",
                        principalTable: "WhatsAppChatMessages",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WhatsAppChatFiles_WhatsAppChats_TenantId_ChatId",
                        columns: x => new { x.TenantId, x.ChatId },
                        principalSchema: "tenant",
                        principalTable: "WhatsAppChats",
                        principalColumns: new[] { "TenantId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWhatsAppChatFiles_ChatId",
                schema: "platform",
                table: "PlatformWhatsAppChatFiles",
                column: "ChatId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWhatsAppChatFiles_CreatedAtUtc_MessageId",
                schema: "platform",
                table: "PlatformWhatsAppChatFiles",
                columns: new[] { "CreatedAtUtc", "MessageId" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWhatsAppChatFiles_FileId",
                schema: "platform",
                table: "PlatformWhatsAppChatFiles",
                column: "FileId",
                unique: true,
                filter: "\"FileId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformWhatsAppChatFiles_MessageId",
                schema: "platform",
                table: "PlatformWhatsAppChatFiles",
                column: "MessageId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppChatFiles_TenantId_ChatId",
                schema: "tenant",
                table: "WhatsAppChatFiles",
                columns: new[] { "TenantId", "ChatId" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppChatFiles_TenantId_CreatedAtUtc_MessageId",
                schema: "tenant",
                table: "WhatsAppChatFiles",
                columns: new[] { "TenantId", "CreatedAtUtc", "MessageId" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppChatFiles_TenantId_FileId",
                schema: "tenant",
                table: "WhatsAppChatFiles",
                columns: new[] { "TenantId", "FileId" },
                unique: true,
                filter: "\"FileId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppChatFiles_TenantId_MessageId",
                schema: "tenant",
                table: "WhatsAppChatFiles",
                columns: new[] { "TenantId", "MessageId" },
                unique: true);

            migrationBuilder.EnableTenantRls("tenant", "WhatsAppChatFiles");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE tenant."WhatsAppChatFiles", platform."PlatformWhatsAppChatFiles" TO mt_app;""");
            migrationBuilder.Sql("""CREATE POLICY whatsapp_chat_file_retention_discovery ON tenant."WhatsAppChatFiles" FOR SELECT TO mt_owner USING (true);""");

            // Transporte PostgreSQL de Wolverine, según DedicatedQueues (ADR 0076).
            migrationBuilder.CreateTable(
                name: "wolverine_queue_whatsapp",
                schema: "messaging",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_whatsapp_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_whatsapp_timestamp ON messaging.wolverine_queue_whatsapp USING btree (timestamp);""");

            migrationBuilder.CreateTable(
                name: "wolverine_queue_whatsapp_scheduled",
                schema: "messaging",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    body = table.Column<byte[]>(type: "bytea", nullable: false),
                    message_type = table.Column<string>(type: "varchar", nullable: false),
                    execution_time = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    keep_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    timestamp = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, defaultValueSql: "now()"),
                },
                constraints: table => table.PrimaryKey("pkey_wolverine_queue_whatsapp_scheduled_id", x => x.id));
            migrationBuilder.Sql("""CREATE INDEX idx_wolverine_queue_whatsapp_scheduled_execution_time ON messaging.wolverine_queue_whatsapp_scheduled USING btree (execution_time);""");
            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE messaging.wolverine_queue_whatsapp, messaging.wolverine_queue_whatsapp_scheduled TO mt_app;""");

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS (SELECT COALESCE((SELECT ps."MaxOrganizationChatRetentionDays" FROM platform."WhatsAppPlatformSettings" ps LIMIT 1), 3650) AS max_days), org_cutoffs AS (SELECT t."Id" AS tenant_id, at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(os."ChatRetentionDays", 90), pl.max_days)) AS before_utc FROM platform."Tenants" t CROSS JOIN platform_limit pl LEFT JOIN tenant."WhatsAppOrganizationSettings" os ON os."TenantId" = t."Id" WHERE t."Kind" = 'Business') SELECT DISTINCT oc.tenant_id FROM org_cutoffs oc WHERE EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" m WHERE m."TenantId" = oc.tenant_id AND (m."Text" IS NOT NULL OR m."AuthorName" IS NOT NULL) AND m."CreatedAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChats" c WHERE c."TenantId" = oc.tenant_id AND c."LastMessagePreview" IS NOT NULL AND c."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppConversationLinks" l WHERE l."BusinessTenantId" = oc.tenant_id AND (l."LastMessagePreview" IS NOT NULL OR l."LastFormName" IS NOT NULL) AND l."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppLinkedMessages" lm WHERE lm."BusinessTenantId" = oc.tenant_id AND (lm."Text" IS NOT NULL OR lm."FormCard" IS NOT NULL) AND lm."CreatedAtUtc" <= oc.before_utc) OR EXISTS ( SELECT 1 FROM tenant."WhatsAppChatFiles" f WHERE f."TenantId" = oc.tenant_id AND f."CreatedAtUtc" <= oc.before_utc ) ORDER BY oc.tenant_id $function$;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE messaging.wolverine_queue_whatsapp, messaging.wolverine_queue_whatsapp_scheduled, tenant."WhatsAppChatFiles", platform."PlatformWhatsAppChatFiles", identity."WhatsAppMessages" IN ACCESS EXCLUSIVE MODE;""");
            // mt_owner inspecciona los vínculos de tenant con la política de lectura del descubridor.
            migrationBuilder.Sql("""DO $guard$ BEGIN IF EXISTS (SELECT 1 FROM messaging.wolverine_queue_whatsapp) OR EXISTS (SELECT 1 FROM messaging.wolverine_queue_whatsapp_scheduled) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChatFiles") OR EXISTS (SELECT 1 FROM platform."PlatformWhatsAppChatFiles") OR EXISTS (SELECT 1 FROM identity."WhatsAppMessages" WHERE "MediaId" IS NOT NULL) THEN RAISE EXCEPTION 'WhatsAppChatFiles cannot be reverted while there are chat attachments or queued downloads.'; END IF; END $guard$;""");
            migrationBuilder.Sql("""DROP TABLE messaging.wolverine_queue_whatsapp, messaging.wolverine_queue_whatsapp_scheduled;""");

            migrationBuilder.Sql("""CREATE OR REPLACE FUNCTION tenant.list_whatsapp_organizations_with_expired_chats(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS (SELECT COALESCE((SELECT ps."MaxOrganizationChatRetentionDays" FROM platform."WhatsAppPlatformSettings" ps LIMIT 1), 3650) AS max_days), org_cutoffs AS (SELECT t."Id" AS tenant_id, at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(os."ChatRetentionDays", 90), pl.max_days)) AS before_utc FROM platform."Tenants" t CROSS JOIN platform_limit pl LEFT JOIN tenant."WhatsAppOrganizationSettings" os ON os."TenantId" = t."Id" WHERE t."Kind" = 'Business') SELECT DISTINCT oc.tenant_id FROM org_cutoffs oc WHERE EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" m WHERE m."TenantId" = oc.tenant_id AND (m."Text" IS NOT NULL OR m."AuthorName" IS NOT NULL) AND m."CreatedAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChats" c WHERE c."TenantId" = oc.tenant_id AND c."LastMessagePreview" IS NOT NULL AND c."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppConversationLinks" l WHERE l."BusinessTenantId" = oc.tenant_id AND (l."LastMessagePreview" IS NOT NULL OR l."LastFormName" IS NOT NULL) AND l."LastMessageAtUtc" <= oc.before_utc) OR EXISTS (SELECT 1 FROM engagement."WhatsAppLinkedMessages" lm WHERE lm."BusinessTenantId" = oc.tenant_id AND (lm."Text" IS NOT NULL OR lm."FormCard" IS NOT NULL) AND lm."CreatedAtUtc" <= oc.before_utc) ORDER BY oc.tenant_id $function$;""");
            migrationBuilder.DropTable(
                name: "PlatformWhatsAppChatFiles",
                schema: "platform");

            migrationBuilder.DropTable(
                name: "WhatsAppChatFiles",
                schema: "tenant");

            migrationBuilder.DropColumn(
                name: "EncryptedFileName",
                schema: "identity",
                table: "WhatsAppMessages");

            migrationBuilder.DropColumn(
                name: "MediaId",
                schema: "identity",
                table: "WhatsAppMessages");

            migrationBuilder.DropColumn(
                name: "MediaMimeType",
                schema: "identity",
                table: "WhatsAppMessages");

            migrationBuilder.DropColumn(
                name: "MediaSha256",
                schema: "identity",
                table: "WhatsAppMessages");
        }
    }
}
