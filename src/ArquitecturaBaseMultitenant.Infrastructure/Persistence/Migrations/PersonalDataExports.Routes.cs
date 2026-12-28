using Microsoft.EntityFrameworkCore.Migrations;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations;

/// <summary>
/// Amplía la función de WhatsAppBroadcastNoticeRoutes en las listas de files, work y alcance global.
/// La reversión restaura el contrato anterior sin tocar los mensajes pendientes ni los permisos.
/// </summary>
public partial class PersonalDataExports
{
    private static void AddDataExportRoutes(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(DataExportRoutes(",'identity.prepare-data-export'", ",'identity.expire-data-export'"));

    private static void RemoveDataExportRoutes(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(DataExportRoutes(string.Empty, string.Empty));

    private static string DataExportRoutes(string prepare, string expire) =>
        "CREATE OR REPLACE FUNCTION messaging.route_message(family_name text, identity_name text, scope_id uuid, body bytea, delay interval) " +
        "RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$ " +
        "DECLARE route dispatch.routes%ROWTYPE; event_key uuid; caller_id uuid; doc jsonb; " +
        "BEGIN " +
        // Una sola ruta por la clave primaria family de dispatch.routes.
        "  SELECT * INTO STRICT route FROM dispatch.routes WHERE family=family_name FOR SHARE; " +
        "  IF NOT route.rabbit THEN RETURN false; END IF; " +
        "  IF identity_name IS NULL OR NOT (CASE family_name " +
        "    WHEN 'forms' THEN identity_name IN ('forms.execute-action','forms.reconcile-action','forms.notify-stalled-action','forms.read-document','forms.extract-document','forms.auto-load-document','forms.prepare-published-document-rereads','forms.resume-activation') " +
        "    WHEN 'formpublications' THEN identity_name IN ('forms.execute-publication') " +
        "    WHEN 'whatsapp' THEN identity_name IN ('whatsapp.download-chat-media','whatsapp.sync-templates','whatsapp.check-flow-deprecation','whatsapp.copy-form-action-notices','whatsapp.copy-form-action-notice','whatsapp.trigger-broadcast','whatsapp.check-broadcasts','whatsapp.recheck-broadcasts') " +
        "    WHEN 'whatsappassistant' THEN identity_name IN ('whatsapp.run-assistant-turns','whatsapp.run-assistant-turn','whatsapp.transcribe-chat-audio','whatsapp.prepare-form-document') " +
        "    WHEN 'whatsapptranscription' THEN identity_name IN ('whatsapp.transcribe-chat-audios') " +
        "    WHEN 'work' THEN identity_name IN ('identity.notify-account-recovery','whatsapp.resend-lost-flow-reply','whatsapp.check-waiting-notices','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion'" + expire + ",'invitations.check-expiries','integrations.check-credential-expiries') " +
        "    WHEN 'files' THEN identity_name IN ('assistant.delete-released-files'" + prepare + ") " +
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
        "     OR (CASE WHEN identity_name IN ('forms.execute-publication','assistant.execute-turn','identity.notify-account-recovery','messaging.drain-outbox','whatsapp.drain-inbound','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion'" + prepare + expire + ",'whatsapp.recheck-broadcasts') " +
        "             THEN scope_id IS NOT NULL " +
        "             WHEN identity_name='whatsapp.resend-lost-flow-reply' AND caller_id IS NULL THEN scope_id IS NULL " +
        "             ELSE scope_id IS DISTINCT FROM caller_id END) " +
        "  THEN RAISE EXCEPTION 'Invalid dispatch scope or schedule'; END IF; " +
        "  event_key := gen_random_uuid(); " +
        "  INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,delivery_at,route_generation) " +
        "    VALUES(event_key,route.origin,event_key,1,identity_name,1,family_name,body,scope_id, " +
        "      CASE WHEN delay>interval '0' THEN clock_timestamp()+delay END,route.generation); " +
        "  RETURN true; END $$;";
}
