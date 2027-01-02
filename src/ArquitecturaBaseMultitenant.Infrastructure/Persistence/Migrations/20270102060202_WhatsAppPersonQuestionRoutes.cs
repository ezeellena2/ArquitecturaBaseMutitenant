using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los tres mensajes de la pregunta de un empleado a su Asistente (E2), en la cola de las ráfagas. Preguntar y entregar van con la organización.
    /// Retomar la pregunta va sin ella, porque también se permite desde el espacio Personal. Entra antes que el código que los manda y conserva la
    /// firma, los permisos y los demás contratos para las dos versiones.
    /// </summary>
    public partial class WhatsAppPersonQuestionRoutes : Migration
    {
        private const string Questions = ",'whatsapp.ask-person-question','whatsapp.deliver-person-answer','whatsapp.resume-person-question'";
        private const string Resume = ",'whatsapp.resume-person-question'";

        private const string UntilQuestions =
            "CREATE OR REPLACE FUNCTION messaging.route_message(family_name text, identity_name text, scope_id uuid, body bytea, delay interval) " +
            "RETURNS boolean LANGUAGE plpgsql SECURITY DEFINER SET search_path=pg_catalog,pg_temp AS $$ " +
            "DECLARE route dispatch.routes%ROWTYPE; event_key uuid; caller_id uuid; doc jsonb; " +
            "BEGIN " +
            // Una sola ruta por la clave primaria family de dispatch.routes.
            "  SELECT * INTO STRICT route FROM dispatch.routes WHERE family=family_name FOR SHARE; " +
            "  IF NOT route.rabbit THEN RETURN false; END IF; " +
            "  IF identity_name IS NULL OR NOT (CASE family_name " +
            "    WHEN 'helpdesk' THEN identity_name='helpdesk.sync-requests' AND scope_id IS NOT NULL " +
            "    WHEN 'forms' THEN identity_name IN ('forms.execute-action','forms.reconcile-action','forms.notify-stalled-action','forms.read-document','forms.extract-document','forms.auto-load-document','forms.prepare-published-document-rereads','forms.resume-activation') " +
            "    WHEN 'formpublications' THEN identity_name IN ('forms.execute-publication') " +
            "    WHEN 'whatsapp' THEN identity_name IN ('whatsapp.download-chat-media','whatsapp.sync-templates','whatsapp.check-flow-deprecation','whatsapp.copy-form-action-notices','whatsapp.copy-form-action-notice','whatsapp.trigger-broadcast','whatsapp.check-broadcasts','whatsapp.recheck-broadcasts') " +
            "    WHEN 'whatsappassistant' THEN identity_name IN ('whatsapp.run-assistant-turns','whatsapp.run-assistant-turn','whatsapp.transcribe-chat-audio','whatsapp.prepare-form-document'";

        private const string UntilResume =
            ") " +
            "    WHEN 'whatsapptranscription' THEN identity_name IN ('whatsapp.transcribe-chat-audios') " +
            "    WHEN 'work' THEN identity_name IN ('identity.notify-account-recovery','whatsapp.resend-lost-flow-reply','whatsapp.check-waiting-notices','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion','identity.expire-data-export','invitations.check-expiries','integrations.check-credential-expiries') " +
            "    WHEN 'files' THEN identity_name IN ('assistant.delete-released-files','identity.prepare-data-export') " +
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
            "     OR (CASE WHEN identity_name IN ('forms.execute-publication','assistant.execute-turn','identity.notify-account-recovery','messaging.drain-outbox','whatsapp.drain-inbound','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion','identity.prepare-data-export','identity.expire-data-export','whatsapp.recheck-broadcasts'";

        private const string UntilTheEnd =
            ") " +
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
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql(UntilQuestions + Questions + UntilResume + Resume + UntilTheEnd);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("LOCK TABLE dispatch.routes, dispatch.dispatch_events IN SHARE ROW EXCLUSIVE MODE;");
            // La versión anterior no sabe leerlos: una pregunta o una respuesta quedarían sin dueño.
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision) WHERE e.contract IN ('whatsapp.ask-person-question','whatsapp.deliver-person-answer','whatsapp.resume-person-question') AND (e.published_at IS NULL OR coalesce(f.status,'ready') NOT IN ('done','failed'))) THEN RAISE EXCEPTION 'Cannot remove the person question routes with pending work'; END IF; END $$;");
            migrationBuilder.Sql(UntilQuestions + UntilResume + UntilTheEnd);
        }
    }
}
