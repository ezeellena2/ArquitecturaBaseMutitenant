using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Los casos de una organización y su seguimiento. Cada función exige que la organización pedida sea la activa y nunca devuelve el cuerpo de un
    /// mensaje ni el nombre de un archivo. El resumen general deja de contar un resultado dudoso cuando alguien lo concilió.
    /// </summary>
    public partial class PlatformWorkCases : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.CreateTable(
                name: "WorkCaseFollowUps",
                schema: "platform",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uuid", nullable: true),
                    FunctionKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    CaseId = table.Column<Guid>(type: "uuid", nullable: false),
                    TakenEventId = table.Column<Guid>(type: "uuid", nullable: true),
                    TakenAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    ResolvedEventId = table.Column<Guid>(type: "uuid", nullable: true),
                    ResolvedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Revision = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkCaseFollowUps", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkCaseFollowUps_CaseId_FunctionKey",
                schema: "platform",
                table: "WorkCaseFollowUps",
                columns: new[] { "CaseId", "FunctionKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WorkCaseFollowUps_UpdatedAtUtc",
                schema: "platform",
                table: "WorkCaseFollowUps",
                column: "UpdatedAtUtc");

            migrationBuilder.Sql("GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE platform.\"WorkCaseFollowUps\" TO mt_app;");

            // Un turno del Asistente y una publicación viajan sin organización. Su dueño sale de su propia fila global.
            migrationBuilder.Sql("CREATE FUNCTION dispatch.work_owner(identity_name text, body bytea) RETURNS uuid " +
                "LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "DECLARE owner uuid; " +
                "BEGIN " +
                "IF identity_name='assistant.execute-turn' AND to_regclass('platform.\"AssistantTurnWorks\"') IS NOT NULL THEN " +
                "EXECUTE 'SELECT \"ScopeTenantId\" FROM platform.\"AssistantTurnWorks\" WHERE \"Id\"=$1' INTO owner USING dispatch.work_id(identity_name,body); " +
                "ELSIF identity_name='forms.execute-publication' AND to_regclass('platform.\"FormPublicationWorks\"') IS NOT NULL THEN " +
                "EXECUTE 'SELECT \"TenantId\" FROM platform.\"FormPublicationWorks\" WHERE \"Id\"=$1' INTO owner USING dispatch.work_id(identity_name,body); " +
                "END IF; " +
                "RETURN owner; " +
                "END $$; ");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION dispatch.work_owner(text,bytea) FROM PUBLIC, mt_app;");

            // Las mismas reglas de problema y de resolución que messaging.read_stuck_work, para un solo ámbito y fila por fila.
            migrationBuilder.Sql("CREATE FUNCTION messaging.read_scope_work( " +
                "scope_id uuid, now_utc timestamptz, window_start timestamptz, publish_before timestamptz, claim_before timestamptz, " +
                "expired_before timestamptz, catalog jsonb, only_id uuid, cap integer) " +
                "RETURNS TABLE(event_id uuid, contract text, kind text, since_utc timestamptz, inserted_at timestamptz, published_at timestamptz, changed_at timestamptz) " +
                "LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "#variable_conflict use_column " +
                "BEGIN " +
                "IF scope_id IS DISTINCT FROM nullif(current_setting('app.tenant_id',true),'')::uuid THEN " +
                "RAISE insufficient_privilege USING MESSAGE='The active scope must match'; " +
                "END IF; " +
                "RETURN QUERY " +
                "WITH candidates AS ( " +
                "SELECT e.event_id AS id, CASE " +
                "WHEN e.quarantined THEN 'unreadable' " +
                "WHEN e.retry_at > now_utc THEN 'retrying' " +
                "WHEN coalesce(e.delivery_at,e.inserted_at) < publish_before THEN 'unpublished' " +
                "END AS problem, NULL::timestamptz AS changed " +
                "FROM dispatch.dispatch_events e " +
                "WHERE e.published_at IS NULL AND coalesce(e.delivery_at,e.inserted_at) <= now_utc " +
                "AND NOT EXISTS (SELECT FROM dispatch.dispatch_effects f " +
                "WHERE (f.origin,f.effect_key,f.revision)=(e.origin,e.effect_key,e.revision)) " +
                "UNION ALL " +
                "SELECT e.event_id, 'unclaimed', NULL::timestamptz " +
                "FROM dispatch.unclaimed_events u JOIN dispatch.dispatch_events e USING(origin,effect_key,revision) " +
                "WHERE e.published_at IS NOT NULL " +
                "AND NOT EXISTS (SELECT FROM dispatch.dispatch_effects f " +
                "WHERE (f.origin,f.effect_key,f.revision)=(e.origin,e.effect_key,e.revision)) " +
                "AND coalesce(e.delivery_at,e.inserted_at) < " +
                "claim_before - make_interval(secs => coalesce((catalog->e.contract->>'timeout')::integer,0)) " +
                "UNION ALL " +
                "SELECT e.event_id, CASE " +
                "WHEN f.status='failed' THEN 'exhausted' " +
                "WHEN f.status='review' THEN 'uncertain' " +
                "WHEN f.status='sending' AND f.lease_expires_at < expired_before THEN 'interrupted' " +
                "WHEN f.status='ready' THEN CASE " +
                "WHEN greatest(coalesce(e.delivery_at,e.inserted_at),f.not_before) < " +
                "claim_before - make_interval(secs => coalesce((catalog->e.contract->>'timeout')::integer,0)) THEN 'unclaimed' " +
                "WHEN f.attempts>0 OR f.not_before IS NOT NULL THEN 'retrying' " +
                "END " +
                "END, coalesce(f.resolved_at,f.first_unknown_at,f.lease_expires_at) " +
                "FROM dispatch.dispatch_effects f JOIN dispatch.dispatch_events e USING(origin,effect_key,revision) " +
                "WHERE f.status<>'done' AND coalesce(e.delivery_at,e.inserted_at) <= now_utc " +
                "), issues AS ( " +
                "SELECT e.event_id AS id,e.contract AS identity,c.problem,c.changed,e.fairness_key,e.inserted_at AS inserted,e.published_at AS published, " +
                "coalesce(e.delivery_at,e.inserted_at) AS due, " +
                "catalog->e.contract->>'resolution' AS resolution, " +
                "CASE WHEN catalog->e.contract->>'resolution' IN ('SameWork','SameSubject') " +
                "THEN dispatch.work_id(e.contract,e.payload) ELSE e.fairness_key END AS subject " +
                "FROM candidates c JOIN dispatch.dispatch_events e ON e.event_id=c.id " +
                "WHERE c.problem IS NOT NULL AND catalog ? e.contract " +
                "AND (only_id IS NULL OR e.event_id=only_id) " +
                "AND coalesce(e.delivery_at,e.inserted_at) >= window_start " +
                "AND CASE WHEN scope_id IS NULL THEN e.tenant_id IS NULL " +
                "ELSE e.tenant_id=scope_id OR (e.tenant_id IS NULL AND dispatch.work_owner(e.contract,e.payload)=scope_id) END " +
                "AND NOT (c.problem='uncertain' AND EXISTS (SELECT FROM platform.\"WorkCaseFollowUps\" r " +
                "WHERE r.\"CaseId\"=e.event_id AND r.\"ResolvedAtUtc\" IS NOT NULL)) " +
                "AND NOT EXISTS (SELECT FROM dispatch.dispatch_effects newer " +
                "WHERE newer.origin=e.origin AND newer.effect_key=e.effect_key AND newer.revision>e.revision " +
                "AND newer.status='done' AND newer.tenant_id IS NOT DISTINCT FROM e.tenant_id) " +
                ") " +
                "SELECT i.id,i.identity,i.problem,i.due,i.inserted,i.published,i.changed " +
                "FROM issues i " +
                "WHERE i.resolution NOT IN ('LaterByOrganization','SameWork','SameSubject') OR NOT EXISTS ( " +
                "SELECT FROM dispatch.dispatch_events n JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision) " +
                "WHERE n.contract=i.identity AND n.fairness_key=i.fairness_key " +
                "AND (CASE WHEN n.contract IN ('assistant.execute-turn','forms.execute-publication','whatsapp.trigger-broadcast') " +
                "THEN dispatch.work_id(n.contract,n.payload) ELSE n.fairness_key END)=i.subject " +
                "AND n.inserted_at>i.inserted AND f.status='done' AND f.tenant_id IS NOT DISTINCT FROM n.tenant_id) " +
                "ORDER BY i.due DESC,i.id DESC LIMIT cap; " +
                "END $$; ");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION messaging.read_scope_work(uuid,timestamptz,timestamptz,timestamptz,timestamptz,timestamptz,jsonb,uuid,integer) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION messaging.read_scope_work(uuid,timestamptz,timestamptz,timestamptz,timestamptz,timestamptz,jsonb,uuid,integer) TO mt_app;");

            // Cada archivo liberado con su último pedido. Los que volvieron a usarse se cuentan aparte y nunca se pueden volver a pedir.
            migrationBuilder.Sql("CREATE FUNCTION messaging.read_released_files(scope_id uuid, released_before timestamptz, window_start timestamptz) " +
                "RETURNS TABLE(file_id uuid, batch_id uuid, released_at timestamptz, requested_at timestamptz, attempted_at timestamptz, " +
                "status text, total integer, rescuable boolean, in_use boolean) " +
                "LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "#variable_conflict use_column " +
                "BEGIN " +
                "IF scope_id IS NULL OR scope_id IS DISTINCT FROM nullif(current_setting('app.tenant_id',true),'')::uuid THEN " +
                "RAISE insufficient_privilege USING MESSAGE='The active scope must match'; " +
                "END IF; " +
                "RETURN QUERY " +
                "WITH latest AS ( " +
                "SELECT w.\"Id\" AS id,w.\"ReleasedAtUtc\" AS released,h.origin,h.effect_key,h.revision " +
                "FROM tenant.\"StoredFiles\" w LEFT JOIN LATERAL ( " +
                "SELECT x.origin,x.effect_key,x.revision FROM dispatch.routes r JOIN dispatch.file_history x USING(origin) " +
                "WHERE r.family='files' AND x.file_id=w.\"Id\" AND x.tenant_id=scope_id ORDER BY x.revision DESC LIMIT 1 " +
                ") h ON true " +
                "WHERE w.\"TenantId\"=scope_id AND w.\"ReleasedAtUtc\"<released_before AND w.\"ReleasedAtUtc\">=window_start " +
                "), tagged AS MATERIALIZED ( " +
                "SELECT l.id,l.released,e.event_id AS batch,coalesce(e.delivery_at,e.inserted_at) AS requested,coalesce(e.file_count,1) AS members, " +
                "CASE WHEN s.attempts>0 THEN coalesce(s.resolved_at,s.first_unknown_at,s.lease_expires_at,s.not_before) END AS attempted, " +
                "CASE WHEN s.status='sending' AND s.lease_expires_at<=statement_timestamp() THEN 'failed' ELSE s.status END AS state " +
                "FROM latest l LEFT JOIN dispatch.dispatch_events e USING(origin,effect_key,revision) " +
                "LEFT JOIN dispatch.dispatch_effects s USING(origin,effect_key,revision) " +
                ") " +
                "SELECT t.id,coalesce(t.batch,scope_id),t.released,t.requested,t.attempted,t.state, " +
                "CASE WHEN t.batch IS NULL THEN 0 ELSE t.members END,messaging.can_rescue_file(t.id,scope_id),false " +
                "FROM tagged t " +
                "UNION ALL " +
                "SELECT f.\"Id\",b.batch,NULL::timestamptz,NULL::timestamptz,NULL::timestamptz,NULL::text,NULL::integer,false,true " +
                "FROM (SELECT DISTINCT x.batch FROM tagged x WHERE x.batch IS NOT NULL) b " +
                "JOIN dispatch.file_members m ON m.event_id=b.batch " +
                "JOIN tenant.\"StoredFiles\" f ON f.\"TenantId\"=scope_id AND f.\"Id\"=m.file_id AND f.\"ReleasedAtUtc\" IS NULL; " +
                "END $$; ");
            migrationBuilder.Sql("REVOKE ALL ON FUNCTION messaging.read_released_files(uuid,timestamptz,timestamptz) FROM PUBLIC;");
            migrationBuilder.Sql("GRANT EXECUTE ON FUNCTION messaging.read_released_files(uuid,timestamptz,timestamptz) TO mt_app;");

            // Cambia solo esta condición de la función vigente y conserva lo demás, con sus permisos.
            migrationBuilder.Sql("DO $patch$ DECLARE body text := pg_get_functiondef('messaging.read_stuck_work(timestamptz,timestamptz,timestamptz,timestamptz,timestamptz,jsonb,integer)'::regprocedure); BEGIN " +
                "IF position('WHERE c.problem IS NOT NULL ' IN body)=0 THEN RAISE EXCEPTION 'Unexpected stuck work function'; END IF; " +
                "EXECUTE replace(body,'WHERE c.problem IS NOT NULL ','WHERE c.problem IS NOT NULL AND NOT (c.problem=''uncertain'' AND EXISTS (SELECT FROM platform.\"WorkCaseFollowUps\" r WHERE r.\"CaseId\"=e.event_id AND r.\"ResolvedAtUtc\" IS NOT NULL)) '); END $patch$; ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            migrationBuilder.Sql("LOCK TABLE platform.\"WorkCaseFollowUps\" IN ACCESS EXCLUSIVE MODE;");
            migrationBuilder.Sql("DO $$ BEGIN IF EXISTS (SELECT FROM platform.\"WorkCaseFollowUps\") THEN RAISE EXCEPTION 'Cannot remove the follow-up of stuck cases'; END IF; END $$;");
            migrationBuilder.Sql("DO $patch$ DECLARE body text := pg_get_functiondef('messaging.read_stuck_work(timestamptz,timestamptz,timestamptz,timestamptz,timestamptz,jsonb,integer)'::regprocedure); BEGIN " +
                "IF position('WHERE c.problem IS NOT NULL AND NOT (c.problem=''uncertain'' AND EXISTS (SELECT FROM platform.\"WorkCaseFollowUps\" r WHERE r.\"CaseId\"=e.event_id AND r.\"ResolvedAtUtc\" IS NOT NULL)) ' IN body)=0 THEN RAISE EXCEPTION 'Unexpected stuck work function'; END IF; " +
                "EXECUTE replace(body,'WHERE c.problem IS NOT NULL AND NOT (c.problem=''uncertain'' AND EXISTS (SELECT FROM platform.\"WorkCaseFollowUps\" r WHERE r.\"CaseId\"=e.event_id AND r.\"ResolvedAtUtc\" IS NOT NULL)) ','WHERE c.problem IS NOT NULL '); END $patch$; ");
            migrationBuilder.Sql("DROP FUNCTION messaging.read_released_files(uuid,timestamptz,timestamptz);");
            migrationBuilder.Sql("DROP FUNCTION messaging.read_scope_work(uuid,timestamptz,timestamptz,timestamptz,timestamptz,timestamptz,jsonb,uuid,integer);");
            migrationBuilder.Sql("DROP FUNCTION dispatch.work_owner(text,bytea);");
            migrationBuilder.DropTable(
                name: "WorkCaseFollowUps",
                schema: "platform");
        }
    }
}
