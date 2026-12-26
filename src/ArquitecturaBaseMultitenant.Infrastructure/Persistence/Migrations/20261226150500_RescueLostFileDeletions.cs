using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// El rescate también toma el borrado que se perdió con la cola de RabbitMQ: el aviso salió, o esperaba su próximo intento, y un día
    /// después de esa fecha sigue sin atenderse. Entre dos intentos pasa como mucho una hora, así que nadie lo está haciendo. Cierra ese
    /// pedido y emite la revisión siguiente: si el aviso perdido aparece, encuentra el suyo cerrado. Las dos funciones conservan su firma,
    /// su tipo y sus permisos, porque también las llama la versión anterior.
    /// </summary>
    public partial class RescueLostFileDeletions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            // Suma al final de la vista cuándo se esperaba el último intento de cada pedido. Null mientras no salió hacia RabbitMQ.
            migrationBuilder.Sql("CREATE OR REPLACE VIEW dispatch.file_history AS " +
                "SELECT x.origin,x.file_id,x.revision,x.route_generation,x.tenant_id,x.contract,s.status,x.effect_key,s.lease_expires_at, " +
                "  CASE WHEN x.published_at IS NOT NULL THEN greatest(x.published_at,x.delivery_at,s.not_before) END AS expected_at " +
                "FROM ( " +
                "  SELECT origin,effect_key AS file_id,revision,route_generation,tenant_id,contract,effect_key,published_at,delivery_at " +
                "  FROM dispatch.dispatch_events WHERE file_count IS NULL AND queue='files' " +
                "  UNION ALL " +
                "  SELECT m.origin,m.file_id,m.revision,e.route_generation,e.tenant_id,e.contract,e.effect_key,e.published_at,e.delivery_at " +
                "  FROM dispatch.file_members m JOIN dispatch.dispatch_events e USING(event_id,origin,revision) " +
                ") x LEFT JOIN dispatch.dispatch_effects s USING(origin,effect_key,revision);");
            SetRescue(migrationBuilder, lost: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("SET LOCAL lock_timeout = '5s';");
            SetRescue(migrationBuilder, lost: false);
            migrationBuilder.Sql("DROP VIEW dispatch.file_history;");
            migrationBuilder.Sql("CREATE VIEW dispatch.file_history AS " +
                "SELECT x.origin,x.file_id,x.revision,x.route_generation,x.tenant_id,x.contract,s.status,x.effect_key,s.lease_expires_at " +
                "FROM ( " +
                "  SELECT origin,effect_key AS file_id,revision,route_generation,tenant_id,contract,effect_key " +
                "  FROM dispatch.dispatch_events WHERE file_count IS NULL AND queue='files' " +
                "  UNION ALL " +
                "  SELECT m.origin,m.file_id,m.revision,e.route_generation,e.tenant_id,e.contract,e.effect_key " +
                "  FROM dispatch.file_members m JOIN dispatch.dispatch_events e USING(event_id,origin,revision) " +
                ") x LEFT JOIN dispatch.dispatch_effects s USING(origin,effect_key,revision);");
            migrationBuilder.Sql("REVOKE ALL ON dispatch.file_history FROM PUBLIC, mt_app;");
        }

        private static void SetRescue(MigrationBuilder migrationBuilder, bool lost)
        {
            // Lo que nadie llegó a tomar recibe su cierre acá. Si una entrega lo toma a la vez, gana ella: su fila ya existe y el
            // archivo deja de cumplir. Lo que esperaba otro intento se compara de nuevo después del bloqueo.
            var missing = lost
                ? "  ), missing AS ( " +
                  "    INSERT INTO dispatch.dispatch_effects(origin,effect_key,revision,tenant_id,status,resolved_at) " +
                  "    SELECT route.origin,effect_key,revision,tenant_id,'failed',clock_timestamp() FROM latest " +
                  "    WHERE status IS NULL AND expected_at<=statement_timestamp()-interval '1 day' ORDER BY effect_key,revision " +
                  "    ON CONFLICT DO NOTHING "
                : "";
            var waiting = lost
                ? " OR (s.status='ready' AND greatest(latest.expected_at,s.not_before)<=statement_timestamp()-interval '1 day')"
                : "";
            var latest = lost ? "h.effect_key,h.revision,h.tenant_id,h.status,h.expected_at" : "h.effect_key,h.revision";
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
                "  WITH latest AS ( " +
                $"    SELECT DISTINCT {latest} FROM unnest(locked_ids,attempts) f(id,retries) CROSS JOIN LATERAL ( " +
                "      SELECT * FROM dispatch.file_history WHERE origin=route.origin AND file_id=f.id ORDER BY revision DESC LIMIT 1 " +
                "    ) h WHERE f.retries>0 AND h.tenant_id IS NOT DISTINCT FROM scope_id AND h.contract='files.delete-stored-files' " +
                missing +
                "  ), idle AS ( " +
                "    SELECT s.effect_key,s.revision FROM dispatch.dispatch_effects s JOIN latest USING(effect_key,revision) " +
                $"    WHERE s.origin=route.origin AND (s.status='review' OR (s.status='sending' AND s.lease_expires_at<=statement_timestamp()){waiting}) " +
                "    ORDER BY s.effect_key,s.revision FOR UPDATE OF s " +
                "  ) " +
                "  UPDATE dispatch.dispatch_effects s SET status='failed',attempts=s.attempts+(s.status='sending')::int, " +
                "    attempt_token=NULL,lease_expires_at=NULL,resolved_at=clock_timestamp() " +
                "  FROM idle WHERE s.origin=route.origin AND s.effect_key=idle.effect_key AND s.revision=idle.revision; " +
                "  WITH classified AS MATERIALIZED ( " +
                "    SELECT f.id,f.retries,h.revision,h.route_generation,h.tenant_id,h.contract,h.status, " +
                "           h.revision IS NULL AND (NOT route.rabbit OR f.retries>0) AS use_legacy " +
                "    FROM unnest(locked_ids,attempts) f(id,retries) LEFT JOIN LATERAL ( " +
                "      SELECT * FROM dispatch.file_history WHERE origin=route.origin AND file_id=f.id ORDER BY revision DESC LIMIT 1 " +
                "    ) h ON true " +
                "  ), batches AS MATERIALIZED ( " +
                "    SELECT gen_random_uuid() AS batch_id,array_agg(id ORDER BY id) AS members, " +
                "           greatest(retries,revision)+1 AS rev,coalesce(route_generation,route.generation) AS generation " +
                "    FROM classified WHERE NOT use_legacy AND (revision IS NULL OR (status='failed' AND retries>0)) " +
                "    GROUP BY greatest(retries,revision),coalesce(route_generation,route.generation) " +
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
            var expected = lost ? ",h.expected_at" : "";
            var overdue = lost ? " OR (coalesce(status,'ready')='ready' AND expected_at<=statement_timestamp()-interval '1 day')" : "";
            migrationBuilder.Sql("CREATE OR REPLACE FUNCTION messaging.can_rescue_file(file_id uuid, scope_id uuid) " +
                "RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "  SELECT $2 IS NOT DISTINCT FROM nullif(current_setting('app.tenant_id',true),'')::uuid " +
                "    AND NOT EXISTS ( " +
                "      SELECT FROM ( " +
                $"        SELECT h.contract,h.status,h.lease_expires_at{expected} FROM dispatch.routes r JOIN dispatch.file_history h USING(origin) " +
                "        WHERE r.family='files' AND h.file_id=$1 AND h.tenant_id IS NOT DISTINCT FROM $2 " +
                "        ORDER BY h.revision DESC LIMIT 1 " +
                "      ) latest WHERE contract<>'files.delete-stored-files' OR (status IN ('failed','review') " +
                $"OR (status='sending' AND lease_expires_at<=statement_timestamp()){overdue}) IS NOT TRUE " +
                "    ) " +
                "$$;");
        }
    }
}
