using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Recuperación de esperas en curso y de la fecha en que vence el Asistente. Se conserva la consulta de la copia anterior hasta el
    /// siguiente despliegue.
    /// La ruta anterior sigue admitiendo las señales por organización al revertir.
    /// </summary>
    public partial class WhatsAppWaitingNoticeRoute : Migration
    {
        private const string Previous = ",'assistant.recheck-budget-alerts'";
        private const string Signal = ",'whatsapp.recheck-waiting-notices'";

        private const string UntilWorkContracts = "CREATE OR REPLACE FUNCTION messaging.route_message(family_name text, identity_name text, scope_id uuid, body bytea, delay interval) " +
            "RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$ " +
            "DECLARE route dispatch.routes%ROWTYPE; event_key uuid; caller_id uuid; doc jsonb; " +
            "BEGIN " +
            "  SELECT * INTO STRICT route FROM dispatch.routes WHERE family=family_name FOR SHARE; " +
            "  IF NOT route.rabbit THEN RETURN false; END IF; " +
            "  IF identity_name IS NULL OR NOT (CASE family_name " +
            "    WHEN 'forms' THEN identity_name IN ('forms.execute-action','forms.reconcile-action','forms.notify-stalled-action','forms.read-document','forms.extract-document','forms.auto-load-document','forms.prepare-published-document-rereads','forms.resume-activation') " +
            "    WHEN 'formpublications' THEN identity_name IN ('forms.execute-publication') " +
            "    WHEN 'whatsapp' THEN identity_name IN ('whatsapp.download-chat-media','whatsapp.sync-templates','whatsapp.check-flow-deprecation','whatsapp.copy-form-action-notices','whatsapp.copy-form-action-notice','whatsapp.trigger-broadcast') " +
            "    WHEN 'whatsappassistant' THEN identity_name IN ('whatsapp.run-assistant-turns','whatsapp.run-assistant-turn','whatsapp.transcribe-chat-audio','whatsapp.prepare-form-document') " +
            "    WHEN 'whatsapptranscription' THEN identity_name IN ('whatsapp.transcribe-chat-audios') " +
            "    WHEN 'work' THEN identity_name IN ('identity.notify-account-recovery','whatsapp.resend-lost-flow-reply','whatsapp.check-waiting-notices'";

        private const string UntilPlatformContracts = ") " +
            "    WHEN 'assistant' THEN identity_name IN ('assistant.execute-turn','assistant.transcribe-audio') " +
            "    WHEN 'outbox' THEN identity_name IN ('messaging.drain-outbox') " +
            "    WHEN 'whatsappinbound' THEN identity_name IN ('whatsapp.drain-inbound') " +
            "    ELSE false END) THEN RAISE EXCEPTION 'Invalid queue contract'; END IF; " +
            "  caller_id := nullif(current_setting('app.tenant_id',true),'')::uuid; " +
            "  doc := convert_from(body,'UTF8')::jsonb; " +
            "  IF delay IS NULL OR delay<interval '0' OR body IS NULL OR jsonb_typeof(doc)<>'object' " +
            "     OR NOT (doc ? 'TenantId') OR (doc->>'TenantId')::uuid IS DISTINCT FROM scope_id " +
            "     OR scope_id='00000000-0000-0000-0000-000000000000'::uuid " +
            "     OR (identity_name='whatsapp.trigger-broadcast' AND (scope_id IS NULL OR coalesce((doc->>'BroadcastId')::uuid,'00000000-0000-0000-0000-000000000000'::uuid)='00000000-0000-0000-0000-000000000000'::uuid)) " +
            "     OR (CASE WHEN identity_name IN ('forms.execute-publication','assistant.execute-turn','identity.notify-account-recovery','messaging.drain-outbox','whatsapp.drain-inbound'";

        private const string UntilTheEnd = ") " +
            "             THEN scope_id IS NOT NULL " +
            "             WHEN identity_name='whatsapp.resend-lost-flow-reply' AND caller_id IS NULL THEN scope_id IS NULL " +
            "             ELSE scope_id IS DISTINCT FROM caller_id END) " +
            "  THEN RAISE EXCEPTION 'Invalid dispatch scope or schedule'; END IF; " +
            "  event_key := gen_random_uuid(); " +
            "  INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,delivery_at,route_generation) " +
            "    VALUES(event_key,route.origin,event_key,1,identity_name,1,family_name,body,scope_id, " +
            "      CASE WHEN delay>interval '0' THEN clock_timestamp()+delay END,route.generation); " +
            "  RETURN true; END $$;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""CREATE FUNCTION tenant.list_whatsapp_organizations_with_open_waits(now_utc timestamp with time zone, after_id uuid, page_size integer) RETURNS SETOF uuid LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog AS $function$ SELECT "TenantId" FROM ( SELECT c."TenantId" FROM tenant."WhatsAppChats" c JOIN tenant."WhatsAppTeams" t ON t."TenantId" = c."TenantId" AND t."Id" = c."TeamId" WHERE t."NotifyAfterMinutes" IS NOT NULL AND c."AssigneeUserId" IS NULL AND c."WaitingSinceUtc" IS NOT NULL UNION SELECT n."TenantId" FROM tenant."WhatsAppTeamNotices" n UNION SELECT a."TenantId" FROM platform."TenantFeatures" a WHERE a."FeatureKey" = 'assistant' AND a."Enabled" AND a."ExpiresAtUtc" > now_utc AND EXISTS (SELECT 1 FROM platform."TenantFeatures" w WHERE w."TenantId" = a."TenantId" AND w."FeatureKey" = 'whatsapp' AND w."Enabled" AND (w."ExpiresAtUtc" IS NULL OR w."ExpiresAtUtc" > now_utc)) ) AS candidates WHERE after_id IS NULL OR "TenantId" > after_id ORDER BY "TenantId" LIMIT page_size $function$;""");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION tenant.list_whatsapp_organizations_with_open_waits(timestamp with time zone, uuid, integer) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION tenant.list_whatsapp_organizations_with_open_waits(timestamp with time zone, uuid, integer) TO mt_app;");
            migrationBuilder.Sql(UntilWorkContracts + Previous + Signal + UntilPlatformContracts + Previous + Signal + UntilTheEnd);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("DROP FUNCTION tenant.list_whatsapp_organizations_with_open_waits(timestamp with time zone, uuid, integer);");
            migrationBuilder.Sql(UntilWorkContracts + Previous + UntilPlatformContracts + Previous + UntilTheEnd);
        }
    }
}
