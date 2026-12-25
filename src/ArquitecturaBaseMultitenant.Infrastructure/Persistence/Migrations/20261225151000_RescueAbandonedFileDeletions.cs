using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El rescate también toma el borrado que quedó en revisión o que reservó una copia que no volvió: repetirlo no daña, y sin
    /// otro pedido el archivo ocupa lugar para siempre. Cierra ese pedido y emite la revisión siguiente. Las dos funciones
    /// conservan su firma, su tipo y sus permisos, porque también las llama la versión anterior.
    /// </summary>
    public partial class RescueAbandonedFileDeletions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // Suma al final de la vista el efecto que atiende cada pedido y hasta cuándo vale su reserva.
            migrationBuilder.Sql("CREATE OR REPLACE VIEW dispatch.file_history AS " +
                "SELECT x.origin,x.file_id,x.revision,x.route_generation,x.tenant_id,x.contract,s.status,x.effect_key,s.lease_expires_at " +
                "FROM ( " +
                "  SELECT origin,effect_key AS file_id,revision,route_generation,tenant_id,contract,effect_key " +
                "  FROM dispatch.dispatch_events WHERE file_count IS NULL AND queue='files' " +
                "  UNION ALL " +
                "  SELECT m.origin,m.file_id,m.revision,e.route_generation,e.tenant_id,e.contract,e.effect_key " +
                "  FROM dispatch.file_members m JOIN dispatch.dispatch_events e USING(event_id,origin,revision) " +
                ") x LEFT JOIN dispatch.dispatch_effects s USING(origin,effect_key,revision);");
            SetRescue(migrationBuilder, abandoned: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            SetRescue(migrationBuilder, abandoned: false);
            migrationBuilder.Sql("DROP VIEW dispatch.file_history;");
            migrationBuilder.Sql("CREATE VIEW dispatch.file_history AS " +
                "SELECT x.origin,x.file_id,x.revision,x.route_generation,x.tenant_id,x.contract,s.status " +
                "FROM ( " +
                "  SELECT origin,effect_key AS file_id,revision,route_generation,tenant_id,contract,effect_key " +
                "  FROM dispatch.dispatch_events WHERE file_count IS NULL AND queue='files' " +
                "  UNION ALL " +
                "  SELECT m.origin,m.file_id,m.revision,e.route_generation,e.tenant_id,e.contract,e.effect_key " +
                "  FROM dispatch.file_members m JOIN dispatch.dispatch_events e USING(event_id,origin,revision) " +
                ") x LEFT JOIN dispatch.dispatch_effects s USING(origin,effect_key,revision);");
            migrationBuilder.Sql("REVOKE ALL ON dispatch.file_history FROM PUBLIC, mt_app;");
        }

        private static void SetRescue(MigrationBuilder migrationBuilder, bool abandoned)
        {
            // Solo para lo que el rescate ya reclamó. Una entrega vieja que llega a la vez espera el bloqueo, encuentra otro xmin
            // y no ejecuta. Si otra copia renovó la reserva después del reclamo, la fila deja de cumplir y no se vuelve a pedir.
            var close = abandoned
                ? "  WITH latest AS ( " +
                  "    SELECT DISTINCT h.effect_key,h.revision FROM unnest(locked_ids,attempts) f(id,retries) CROSS JOIN LATERAL ( " +
                  "      SELECT * FROM dispatch.file_history WHERE origin=route.origin AND file_id=f.id ORDER BY revision DESC LIMIT 1 " +
                  "    ) h WHERE f.retries>0 AND h.tenant_id IS NOT DISTINCT FROM scope_id AND h.contract='files.delete-stored-files' " +
                  "  ), idle AS ( " +
                  "    SELECT s.effect_key,s.revision FROM dispatch.dispatch_effects s JOIN latest USING(effect_key,revision) " +
                  "    WHERE s.origin=route.origin AND (s.status='review' OR (s.status='sending' AND s.lease_expires_at<=statement_timestamp())) " +
                  "    ORDER BY s.effect_key,s.revision FOR UPDATE OF s " +
                  "  ) " +
                  "  UPDATE dispatch.dispatch_effects s SET status='failed',attempts=s.attempts+(s.status='sending')::int, " +
                  "    attempt_token=NULL,lease_expires_at=NULL,resolved_at=clock_timestamp() " +
                  "  FROM idle WHERE s.origin=route.origin AND s.effect_key=idle.effect_key AND s.revision=idle.revision; "
                : "";
            // La revisión siempre avanza, también si alguien volvió el contador a cero para reintentar a mano.
            var last = abandoned ? "greatest(retries,revision)" : "retries";
            var claimed = abandoned ? "retries>0" : "retries+1>revision";
            migrationBuilder.Sql("CREATE OR REPLACE FUNCTION messaging.route_files(ids uuid[], scope_id uuid, delay interval) " +
                "RETURNS uuid[] LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "DECLARE route dispatch.routes%ROWTYPE; legacy uuid[]; matched int; locked_ids uuid[]; attempts integer[]; " +
                "BEGIN " +
                "  IF scope_id IS DISTINCT FROM nullif(current_setting('app.tenant_id',true),'')::uuid " +
                "     OR scope_id='00000000-0000-0000-0000-000000000000'::uuid " +
                "     OR ids IS NULL OR cardinality(ids) NOT BETWEEN 1 AND 100 OR array_ndims(ids)<>1 " +
                "     OR array_position(ids,NULL) IS NOT NULL OR delay IS NULL OR delay<interval '0' " +
                "  THEN RAISE EXCEPTION 'Invalid file delivery'; END IF; " +
                "  SELECT * INTO STRICT route FROM dispatch.routes WHERE family='files' ORDER BY family FOR SHARE; " +
                "  IF route.origin IS NULL THEN RETURN ids; END IF; " +
                "  IF scope_id IS NULL THEN " +
                "    SELECT array_agg(f.\"Id\" ORDER BY f.\"Id\"),array_agg(f.\"CleanupAttempts\" ORDER BY f.\"Id\") INTO locked_ids,attempts FROM ( " +
                "      SELECT \"Id\",\"CleanupAttempts\" FROM platform.\"PlatformStoredFiles\" " +
                "      WHERE \"Id\"=ANY(ids) AND \"ReleasedAtUtc\" IS NOT NULL ORDER BY \"Id\" FOR UPDATE " +
                "    ) f; " +
                "  ELSE " +
                "    SELECT array_agg(f.\"Id\" ORDER BY f.\"Id\"),array_agg(f.\"CleanupAttempts\" ORDER BY f.\"Id\") INTO locked_ids,attempts FROM ( " +
                "      SELECT \"Id\",\"CleanupAttempts\" FROM tenant.\"StoredFiles\" " +
                "      WHERE \"TenantId\"=scope_id AND \"Id\"=ANY(ids) AND \"ReleasedAtUtc\" IS NOT NULL ORDER BY \"Id\" FOR UPDATE " +
                "    ) f; " +
                "  END IF; " +
                "  IF cardinality(locked_ids) IS DISTINCT FROM cardinality(ids) THEN RAISE EXCEPTION 'Invalid released files'; END IF; " +
                close +
                "  WITH classified AS MATERIALIZED ( " +
                "    SELECT f.id,f.retries,h.revision,h.route_generation,h.tenant_id,h.contract,h.status, " +
                "           h.revision IS NULL AND (NOT route.rabbit OR f.retries>0) AS use_legacy " +
                "    FROM unnest(locked_ids,attempts) f(id,retries) LEFT JOIN LATERAL ( " +
                "      SELECT * FROM dispatch.file_history WHERE origin=route.origin AND file_id=f.id ORDER BY revision DESC LIMIT 1 " +
                "    ) h ON true " +
                "  ), batches AS MATERIALIZED ( " +
                "    SELECT gen_random_uuid() AS batch_id,array_agg(id ORDER BY id) AS members, " +
                $"           {last}+1 AS rev,coalesce(route_generation,route.generation) AS generation " +
                $"    FROM classified WHERE NOT use_legacy AND (revision IS NULL OR (status='failed' AND {claimed})) " +
                $"    GROUP BY {last},coalesce(route_generation,route.generation) " +
                "  ), emitted AS ( " +
                "    INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,delivery_at,route_generation,file_count) " +
                "    SELECT batch_id,route.origin,CASE WHEN cardinality(members)=1 THEN members[1] ELSE batch_id END,rev, " +
                "           'files.delete-stored-files',1,'files',convert_to(jsonb_build_object('TenantId',scope_id,'FileIds',members)::text,'UTF8'), " +
                "           scope_id,CASE WHEN delay>interval '0' THEN clock_timestamp()+delay END,generation,cardinality(members) " +
                "    FROM batches RETURNING event_id " +
                "  ), linked AS ( " +
                "    INSERT INTO dispatch.file_members(origin,file_id,revision,event_id) " +
                "    SELECT route.origin,m.id,b.rev,b.batch_id FROM batches b JOIN emitted e ON b.batch_id=e.event_id " +
                "    CROSS JOIN LATERAL unnest(b.members) m(id) ORDER BY m.id " +
                "  ) " +
                "  SELECT count(*) FILTER (WHERE revision IS NULL OR (tenant_id IS NOT DISTINCT FROM scope_id AND contract='files.delete-stored-files')), " +
                "         coalesce(array_agg(id ORDER BY id) FILTER (WHERE use_legacy),ARRAY[]::uuid[]) " +
                "    INTO matched,legacy FROM classified; " +
                "  IF matched<>cardinality(ids) THEN RAISE EXCEPTION 'Invalid released files'; END IF; " +
                "  RETURN legacy; " +
                "END $$;");
            var lease = abandoned ? ",h.lease_expires_at" : "";
            var busy = abandoned
                ? "(status IN ('failed','review') OR (status='sending' AND lease_expires_at<=statement_timestamp())) IS NOT TRUE"
                : "status IS DISTINCT FROM 'failed'";
            migrationBuilder.Sql("CREATE OR REPLACE FUNCTION messaging.can_rescue_file(file_id uuid, scope_id uuid) " +
                "RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "  SELECT $2 IS NOT DISTINCT FROM nullif(current_setting('app.tenant_id',true),'')::uuid " +
                "    AND NOT EXISTS ( " +
                "      SELECT FROM ( " +
                $"        SELECT h.contract,h.status{lease} FROM dispatch.routes r JOIN dispatch.file_history h USING(origin) " +
                "        WHERE r.family='files' AND h.file_id=$1 AND h.tenant_id IS NOT DISTINCT FROM $2 " +
                "        ORDER BY h.revision DESC LIMIT 1 " +
                $"      ) latest WHERE contract<>'files.delete-stored-files' OR {busy} " +
                "    ) " +
                "$$;");
        }
    }
}
