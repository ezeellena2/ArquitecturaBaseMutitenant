using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los dos avisos con los que avanzan las difusiones sin el recorrido de cada cinco minutos (trabajo 12): el que mira todas las de una
    /// organización, que además usa la marca del turno para no juntarse, y el de Plataforma, que va siempre sin organización. La marca suma cómo
    /// reemplazar a un turno que se pudo perder con la suya puesta. Entra antes que el código que los manda, y conserva la firma, los permisos y
    /// los demás contratos para las dos versiones. Volver atrás no espera a que se consuman: lo pendiente está en las difusiones, y la versión
    /// anterior las recorre por reloj.
    /// </summary>
    public partial class WhatsAppBroadcastNoticeRoutes : Migration
    {
        private const string Check = ",'whatsapp.check-broadcasts'";
        private const string Recheck = ",'whatsapp.recheck-broadcasts'";
        private const string Replace = ",'replace'";
        private const string OrReplace = " OR operation='replace'";

        private const string UntilWhatsApp = "CREATE OR REPLACE FUNCTION messaging.route_message(family_name text, identity_name text, scope_id uuid, body bytea, delay interval) " +
            "RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$ " +
            "DECLARE route dispatch.routes%ROWTYPE; event_key uuid; caller_id uuid; doc jsonb; " +
            "BEGIN " +
            "  SELECT * INTO STRICT route FROM dispatch.routes WHERE family=family_name FOR SHARE; " +
            "  IF NOT route.rabbit THEN RETURN false; END IF; " +
            "  IF identity_name IS NULL OR NOT (CASE family_name " +
            "    WHEN 'forms' THEN identity_name IN ('forms.execute-action','forms.reconcile-action','forms.notify-stalled-action','forms.read-document','forms.extract-document','forms.auto-load-document','forms.prepare-published-document-rereads','forms.resume-activation') " +
            "    WHEN 'formpublications' THEN identity_name IN ('forms.execute-publication') " +
            "    WHEN 'whatsapp' THEN identity_name IN ('whatsapp.download-chat-media','whatsapp.sync-templates','whatsapp.check-flow-deprecation','whatsapp.copy-form-action-notices','whatsapp.copy-form-action-notice','whatsapp.trigger-broadcast'";

        private const string UntilPlatform = ") " +
            "    WHEN 'whatsappassistant' THEN identity_name IN ('whatsapp.run-assistant-turns','whatsapp.run-assistant-turn','whatsapp.transcribe-chat-audio','whatsapp.prepare-form-document') " +
            "    WHEN 'whatsapptranscription' THEN identity_name IN ('whatsapp.transcribe-chat-audios') " +
            "    WHEN 'work' THEN identity_name IN ('identity.notify-account-recovery','whatsapp.resend-lost-flow-reply','whatsapp.check-waiting-notices','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion','invitations.check-expiries','integrations.check-credential-expiries') " +
            "    WHEN 'files' THEN identity_name IN ('assistant.delete-released-files') " +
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
            "     OR (CASE WHEN identity_name IN ('forms.execute-publication','assistant.execute-turn','identity.notify-account-recovery','messaging.drain-outbox','whatsapp.drain-inbound','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion'";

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

        private const string UntilTurnContracts = "CREATE OR REPLACE FUNCTION messaging.hold_turn(family_name text, identity_name text, scope_id uuid, lane_id integer, token uuid, operation text, delay interval, ttl interval) " +
            "RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$ " +
            "DECLARE key_id uuid := coalesce(scope_id,'00000000-0000-0000-0000-000000000000'::uuid); active boolean; instant timestamptz; " +
            "BEGIN " +
            "  SELECT origin IS NOT NULL INTO STRICT active FROM dispatch.routes WHERE family=family_name FOR SHARE; " +
            "  IF NOT active THEN RETURN NULL; END IF; " +
            "  IF identity_name IS NULL OR NOT (CASE family_name " +
            "      WHEN 'forms' THEN identity_name='forms.execute-action' " +
            "      WHEN 'whatsapp' THEN identity_name IN ('whatsapp.download-chat-media','whatsapp.copy-form-action-notices'";

        private const string UntilTurnOperations = ") " +
            "      WHEN 'whatsappassistant' THEN identity_name='whatsapp.run-assistant-turns' " +
            "      WHEN 'whatsapptranscription' THEN identity_name='whatsapp.transcribe-chat-audios' " +
            "      ELSE false END) " +
            "    OR scope_id IS DISTINCT FROM nullif(current_setting('app.tenant_id',true),'')::uuid " +
            "    OR scope_id='00000000-0000-0000-0000-000000000000'::uuid " +
            "    OR token IS NULL OR lane_id IS NULL OR lane_id<0 OR lane_id>(CASE WHEN identity_name='whatsapp.run-assistant-turns' THEN 3 ELSE 0 END) " +
            "  THEN RAISE EXCEPTION 'Invalid turn scope'; END IF; " +
            "  IF operation='release' THEN " +
            "    DELETE FROM dispatch.turn_reservations WHERE contract=identity_name AND tenant_key=key_id AND lane=lane_id AND turn_id=token; " +
            "    RETURN FOUND; " +
            "  END IF; " +
            "  IF operation IS NULL OR operation NOT IN ('enqueue','consume'";

        private const string UntilTurnWinner = ") OR delay IS NULL OR delay<interval '0' OR ttl IS NULL OR ttl<=delay " +
            "  THEN RAISE EXCEPTION 'Invalid turn duration'; END IF; " +
            "  instant := clock_timestamp(); " +
            "  INSERT INTO dispatch.turn_reservations AS m(contract,tenant_key,lane,turn_id,due_at,expires_at) " +
            "    VALUES(identity_name,key_id,lane_id,token,instant+delay,instant+ttl) " +
            "    ON CONFLICT(contract,tenant_key,lane) DO UPDATE SET turn_id=excluded.turn_id,due_at=excluded.due_at,expires_at=excluded.expires_at " +
            "    WHERE m.turn_id=token OR m.expires_at<=clock_timestamp() OR (operation='enqueue' AND m.due_at>excluded.due_at)";

        private const string UntilTurnEnd = "; " +
            "  RETURN FOUND; " +
            "END $$;";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql(UntilWhatsApp + Check + Recheck + UntilPlatform + Recheck + UntilTheEnd);
            migrationBuilder.Sql(UntilTurnContracts + Check + UntilTurnOperations + Replace + UntilTurnWinner + OrReplace + UntilTurnEnd);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql(UntilWhatsApp + UntilPlatform + UntilTheEnd);
            migrationBuilder.Sql(UntilTurnContracts + UntilTurnOperations + UntilTurnWinner + UntilTurnEnd);
        }
    }
}
