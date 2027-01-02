using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El horario que elige un operador, los permisos para cambiarlo, correr un trabajo y mirar o intervenir un caso, y el mensaje que aplica los
    /// horarios, en la cola común y sin organización. La ruta parte de la vigente y conserva su firma, sus permisos y los demás contratos para
    /// las dos versiones.
    /// </summary>
    public partial class ScheduledJobPolicies : Migration
    {
        private const string Apply = ",'platform.apply-scheduled-jobs'";

        private const string UntilWork =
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
            "    WHEN 'whatsappassistant' THEN identity_name IN ('whatsapp.run-assistant-turns','whatsapp.run-assistant-turn','whatsapp.transcribe-chat-audio','whatsapp.prepare-form-document','whatsapp.ask-person-question','whatsapp.deliver-person-answer','whatsapp.resume-person-question','whatsapp.save-assistant-action') " +
            "    WHEN 'whatsapptranscription' THEN identity_name IN ('whatsapp.transcribe-chat-audios') " +
            "    WHEN 'work' THEN identity_name IN ('identity.notify-account-recovery','whatsapp.resend-lost-flow-reply','whatsapp.check-waiting-notices','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion','identity.expire-data-export','invitations.check-expiries','integrations.check-credential-expiries'";

        private const string UntilPlatformScope =
            ") " +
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
            "     OR (CASE WHEN identity_name IN ('forms.execute-publication','assistant.execute-turn','identity.notify-account-recovery','messaging.drain-outbox','whatsapp.drain-inbound','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices','identity.process-account-deletion','identity.prepare-data-export','identity.expire-data-export','whatsapp.recheck-broadcasts','whatsapp.resume-person-question'";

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
            migrationBuilder.CreateTable(
                name: "ScheduledJobPolicies",
                schema: "platform",
                columns: table => new
                {
                    JobId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    Mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Days = table.Column<int[]>(type: "integer[]", nullable: false),
                    TimeOfDay = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    TimeZoneId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    PausedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    PausedUntilUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ScheduledJobPolicies", x => x.JobId);
                });

            migrationBuilder.Sql("""GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform."ScheduledJobPolicies" TO mt_app;""");
            migrationBuilder.Sql(UntilWork + Apply + UntilPlatformScope + Apply + UntilTheEnd);

            // La asignación decide quién puede delegar. El lock va en su propia sentencia: así la siguiente ya ve la edición y el
            // evento que se confirmaron mientras esperaba.
            migrationBuilder.Sql(
                """SELECT 1 FROM platform."PlatformPermissionAssignments" WHERE 'platform.operators.manage' = ANY("Permissions") """ +
                """ORDER BY "Id" FOR UPDATE;""");

            // Los recibe quien administra operadores, que después los reparte. Un permiso que alguien quitó no vuelve solo, y sin «Ver
            // trabajos», que todos incluyen, no se da ninguno.
            migrationBuilder.Sql(
                """WITH candidates AS (SELECT assignment."Id", ARRAY(""" +
                """SELECT permission.code FROM (VALUES ('platform.jobs.manage', 1), ('platform.jobs.run', 2), ('platform.jobs.inspect', 3), ('platform.jobs.review', 4), ('platform.jobs.recover', 5)) AS permission(code, ordinal) """ +
                """WHERE NOT (permission.code = ANY(assignment."Permissions")) """ +
                """AND NOT EXISTS (SELECT FROM platform."SecurityEvents" ev WHERE ev."TargetAccountId" = assignment."UserId" """ +
                """AND ev."Type" = 'PlatformOperatorPermissionsChanged' """ +
                """AND (ev."Changes" -> permission.code ->> 'after' = 'false' """ +
                """OR (NOT ('platform.jobs.read' = ANY(assignment."Permissions")) """ +
                """AND ev."Changes" -> 'platform.jobs.read' ->> 'after' = 'false'))) ORDER BY permission.ordinal) AS missing """ +
                """FROM platform."PlatformPermissionAssignments" AS assignment WHERE 'platform.operators.manage' = ANY(assignment."Permissions") """ +
                """AND NOT (ARRAY['platform.jobs.manage', 'platform.jobs.run', 'platform.jobs.inspect', 'platform.jobs.review', 'platform.jobs.recover'] <@ assignment."Permissions") """ +
                """), """ +
                """changed AS (UPDATE platform."PlatformPermissionAssignments" AS assignment """ +
                """SET "Permissions" = assignment."Permissions" || candidates.missing FROM candidates """ +
                """WHERE assignment."Id" = candidates."Id" AND cardinality(candidates.missing) > 0 """ +
                """RETURNING assignment."UserId", candidates.missing) """ +
                """INSERT INTO platform."SecurityEvents" ("Id", "Type", "ActorKind", "ActorId", "TargetAccountId", "Reason", "OccurredAtUtc", "Changes") """ +
                """SELECT uuidv7(), 'PlatformOperatorPermissionsChanged', 'System', '00000000-0000-0000-0000-000000000000'::uuid, """ +
                """changed."UserId", 'Platform operator job control permissions upgrade', CURRENT_TIMESTAMP, """ +
                """(SELECT jsonb_object_agg(permission, jsonb_build_object('before', false, 'after', true)) """ +
                """FROM unnest(changed.missing) AS permission) FROM changed;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("LOCK TABLE platform.\"ScheduledJobPolicies\", dispatch.routes, dispatch.dispatch_events IN ACCESS EXCLUSIVE MODE;");
            // La versión anterior repondría el horario del código sin avisar, también el de un trabajo desactivado.
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT FROM platform.\"ScheduledJobPolicies\") THEN RAISE EXCEPTION 'Cannot remove the saved job schedules'; END IF; END $$;");
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision) WHERE e.contract='platform.apply-scheduled-jobs' AND (e.published_at IS NULL OR coalesce(f.status,'ready') NOT IN ('done','failed'))) THEN RAISE EXCEPTION 'Cannot remove the job schedule route with pending work'; END IF; END $$;");
            migrationBuilder.Sql(UntilWork + UntilPlatformScope + UntilTheEnd);
            // Los permisos pueden haber sido delegados también por una persona: se conservan, como sus eventos.
            migrationBuilder.DropTable(
                name: "ScheduledJobPolicies",
                schema: "platform");
        }
    }
}
