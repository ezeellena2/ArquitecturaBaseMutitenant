using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class QueueDispatchRoutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""INSERT INTO dispatch.routes(family,generation,rabbit) VALUES ('forms',1,false),('formpublications',1,false),('whatsapp',1,false),('whatsappassistant',1,false),('whatsapptranscription',1,false),('work',1,false),('assistant',1,false),('outbox',1,false),('whatsappinbound',1,false);""");
            migrationBuilder.Sql("CREATE FUNCTION messaging.route_message(family_name text, identity_name text, scope_id uuid, body bytea, delay interval) " +
                "RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$ " +
                "DECLARE route dispatch.routes%ROWTYPE; event_key uuid; caller_id uuid; doc jsonb; " +
                "BEGIN " +
                "  SELECT * INTO STRICT route FROM dispatch.routes WHERE family=family_name FOR SHARE; " +
                "  IF NOT route.rabbit OR (family_name='whatsapp' AND identity_name='whatsapp.trigger-broadcast') THEN RETURN false; END IF; " +
                "  IF identity_name IS NULL OR NOT (CASE family_name " +
                "    WHEN 'forms' THEN identity_name IN ('forms.execute-action','forms.reconcile-action','forms.notify-stalled-action','forms.read-document','forms.extract-document','forms.auto-load-document','forms.prepare-published-document-rereads','forms.resume-activation') " +
                "    WHEN 'formpublications' THEN identity_name IN ('forms.execute-publication') " +
                "    WHEN 'whatsapp' THEN identity_name IN ('whatsapp.download-chat-media','whatsapp.sync-templates','whatsapp.check-flow-deprecation','whatsapp.copy-form-action-notices','whatsapp.copy-form-action-notice') " +
                "    WHEN 'whatsappassistant' THEN identity_name IN ('whatsapp.run-assistant-turns','whatsapp.run-assistant-turn','whatsapp.transcribe-chat-audio','whatsapp.prepare-form-document') " +
                "    WHEN 'whatsapptranscription' THEN identity_name IN ('whatsapp.transcribe-chat-audios') " +
                "    WHEN 'work' THEN identity_name IN ('identity.notify-account-recovery','whatsapp.resend-lost-flow-reply','whatsapp.check-waiting-notices') " +
                "    WHEN 'assistant' THEN identity_name IN ('assistant.execute-turn','assistant.transcribe-audio') " +
                "    WHEN 'outbox' THEN identity_name IN ('messaging.drain-outbox') " +
                "    WHEN 'whatsappinbound' THEN identity_name IN ('whatsapp.drain-inbound') " +
                "    ELSE false END) THEN RAISE EXCEPTION 'Invalid queue contract'; END IF; " +
                "  caller_id := nullif(current_setting('app.tenant_id',true),'')::uuid; " +
                "  doc := convert_from(body,'UTF8')::jsonb; " +
                "  IF delay IS NULL OR delay<interval '0' OR body IS NULL OR jsonb_typeof(doc)<>'object' " +
                "     OR NOT (doc ? 'TenantId') OR (doc->>'TenantId')::uuid IS DISTINCT FROM scope_id " +
                "     OR scope_id='00000000-0000-0000-0000-000000000000'::uuid " +
                "     OR (CASE WHEN identity_name IN ('forms.execute-publication','assistant.execute-turn','identity.notify-account-recovery','messaging.drain-outbox','whatsapp.drain-inbound') " +
                "             THEN scope_id IS NOT NULL " +
                "             WHEN identity_name='whatsapp.resend-lost-flow-reply' AND caller_id IS NULL THEN scope_id IS NULL " +
                "             ELSE scope_id IS DISTINCT FROM caller_id END) " +
                "  THEN RAISE EXCEPTION 'Invalid dispatch scope or schedule'; END IF; " +
                "  event_key := gen_random_uuid(); " +
                "  INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,delivery_at,route_generation) " +
                "    VALUES(event_key,route.origin,event_key,1,identity_name,1,family_name,body,scope_id, " +
                "      CASE WHEN delay>interval '0' THEN clock_timestamp()+delay END,route.generation); " +
                "  RETURN true; END $$;");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION messaging.route_message(text,text,uuid,bytea,interval) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION messaging.route_message(text,text,uuid,bytea,interval) TO mt_app;""");
            migrationBuilder.Sql("CREATE OR REPLACE VIEW dispatch.file_history AS " +
                "SELECT x.origin,x.file_id,x.revision,x.route_generation,x.tenant_id,x.contract,s.status " +
                "FROM ( " +
                "  SELECT origin,effect_key AS file_id,revision,route_generation,tenant_id,contract,effect_key " +
                "  FROM dispatch.dispatch_events WHERE file_count IS NULL AND queue='files' " +
                "  UNION ALL " +
                "  SELECT m.origin,m.file_id,m.revision,e.route_generation,e.tenant_id,e.contract,e.effect_key " +
                "  FROM dispatch.file_members m JOIN dispatch.dispatch_events e USING(event_id,origin,revision) " +
                ") x LEFT JOIN dispatch.dispatch_effects s USING(origin,effect_key,revision);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE dispatch.routes, dispatch.dispatch_events IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS(SELECT FROM dispatch.routes WHERE family<>'files' AND rabbit) OR EXISTS(SELECT FROM dispatch.dispatch_events WHERE queue<>'files') THEN RAISE EXCEPTION 'Cannot drop active routes or event history'; END IF; END $$;""");
            migrationBuilder.Sql("""DROP FUNCTION messaging.route_message(text,text,uuid,bytea,interval);""");
            migrationBuilder.Sql("""DELETE FROM dispatch.routes WHERE family<>'files';""");
            migrationBuilder.Sql("CREATE OR REPLACE VIEW dispatch.file_history AS " +
                "SELECT x.origin,x.file_id,x.revision,x.route_generation,x.tenant_id,x.contract,s.status " +
                "FROM ( " +
                "  SELECT origin,effect_key AS file_id,revision,route_generation,tenant_id,contract,effect_key " +
                "  FROM dispatch.dispatch_events WHERE file_count IS NULL " +
                "  UNION ALL " +
                "  SELECT m.origin,m.file_id,m.revision,e.route_generation,e.tenant_id,e.contract,e.effect_key " +
                "  FROM dispatch.file_members m JOIN dispatch.dispatch_events e USING(event_id,origin,revision) " +
                ") x LEFT JOIN dispatch.dispatch_effects s USING(origin,effect_key,revision);");
        }
    }
}
