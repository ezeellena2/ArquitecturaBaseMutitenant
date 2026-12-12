using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class WhatsAppChatTranscripts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            // ADR 0060: la versiÃ³n anterior omite el proveedor desconocido (0064 Â§6) y las columnas son anulables.
            // Se escribe en esta versiÃ³n por la excepciÃ³n de E23. OpenAI se siembra mediante el contribuidor de la aplicaciÃ³n.
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.AddColumn<byte[]>(
                name: "Transcript",
                schema: "tenant",
                table: "WhatsAppChatMessages",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "TranscriptionFailed",
                schema: "tenant",
                table: "WhatsAppChatMessages",
                type: "boolean",
                nullable: true);

            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_expired_chat_audio(at_utc timestamp with time zone) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ WITH platform_limit AS ( SELECT COALESCE((SELECT settings."MaxOrganizationChatRetentionDays" FROM platform."WhatsAppPlatformSettings" AS settings LIMIT 1), 3650) AS max_days ) SELECT org."Id" FROM platform."Tenants" AS org CROSS JOIN platform_limit LEFT JOIN tenant."WhatsAppOrganizationSettings" AS settings ON settings."TenantId" = org."Id" WHERE org."Kind" = 'Business' AND EXISTS ( SELECT 1 FROM tenant."WhatsAppChatMessages" AS message WHERE message."TenantId" = org."Id" AND (message."Transcript" IS NOT NULL OR message."TranscriptionFailed" IS NOT NULL) AND message."CreatedAtUtc" <= at_utc - pg_catalog.make_interval(days => LEAST(COALESCE(settings."ChatRetentionDays", 90), platform_limit.max_days))) ORDER BY org."Id" $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_expired_chat_audio(timestamp with time zone) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_expired_chat_audio(timestamp with time zone) TO mt_app;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("""LOCK TABLE tenant."WhatsAppChatMessages", tenant."WhatsAppChats" IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatMessages" NO FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChats" NO FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT 1 FROM tenant."WhatsAppChatMessages" WHERE "Transcript" IS NOT NULL OR "TranscriptionFailed" IS NOT NULL) OR EXISTS (SELECT 1 FROM tenant."WhatsAppChats" WHERE "NeedsPersonReason" = 'AudioTranscriptionFailed') THEN RAISE EXCEPTION 'WhatsAppChatTranscripts cannot be downgraded with a recorded transcription'; END IF; END $$;""");
            migrationBuilder.Sql("""ALTER TABLE tenant."WhatsAppChatMessages" FORCE ROW LEVEL SECURITY; ALTER TABLE tenant."WhatsAppChats" FORCE ROW LEVEL SECURITY;""");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_expired_chat_audio(timestamp with time zone);");
            migrationBuilder.DropColumn(
                name: "Transcript",
                schema: "tenant",
                table: "WhatsAppChatMessages");

            migrationBuilder.DropColumn(
                name: "TranscriptionFailed",
                schema: "tenant",
                table: "WhatsAppChatMessages");
        }
    }
}
