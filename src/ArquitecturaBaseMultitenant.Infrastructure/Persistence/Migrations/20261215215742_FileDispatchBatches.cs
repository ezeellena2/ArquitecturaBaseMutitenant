using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FileDispatchBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            // Infraestructura privada del outbox. Los eventos ya pendientes conservan file_count nulo.
            migrationBuilder.AddColumn<int>(name: "file_count", schema: "dispatch", table: "dispatch_events", nullable: true);
            migrationBuilder.CreateTable(
                name: "file_members", schema: "dispatch",
                columns: t => new
                {
                    origin = t.Column<string>(nullable: false),
                    file_id = t.Column<Guid>(nullable: false),
                    revision = t.Column<int>(nullable: false),
                    event_id = t.Column<Guid>(nullable: false)
                },
                constraints: t =>
                {
                    t.PrimaryKey("pk_file_members", x => new { x.origin, x.file_id, x.revision });
                    t.ForeignKey("fk_file_members_event", x => x.event_id, principalSchema: "dispatch", principalTable: "dispatch_events", principalColumn: "event_id");
                });
            migrationBuilder.CreateIndex(name: "ix_file_members_event", schema: "dispatch", table: "file_members", column: "event_id");
            migrationBuilder.Sql("""REVOKE ALL ON dispatch.file_members FROM PUBLIC, mt_app;""");

            // La vista también cubre escrituras individuales anteriores sin copiar el historial al desplegar.
            migrationBuilder.Sql("CREATE VIEW dispatch.file_history AS " +
                "SELECT x.origin,x.file_id,x.revision,x.route_generation,x.tenant_id,x.contract,s.status " +
                "FROM ( " +
                "  SELECT origin,effect_key AS file_id,revision,route_generation,tenant_id,contract,effect_key " +
                "  FROM dispatch.dispatch_events WHERE file_count IS NULL " +
                "  UNION ALL " +
                "  SELECT m.origin,m.file_id,m.revision,e.route_generation,e.tenant_id,e.contract,e.effect_key " +
                "  FROM dispatch.file_members m JOIN dispatch.dispatch_events e USING(event_id,origin,revision) " +
                ") x LEFT JOIN dispatch.dispatch_effects s USING(origin,effect_key,revision);");
            migrationBuilder.Sql("""REVOKE ALL ON dispatch.file_history FROM PUBLIC, mt_app;""");
            // Conservar las implementaciones anteriores solo para el Down sin datos.
            migrationBuilder.Sql("""ALTER FUNCTION messaging.route_files(uuid[],uuid,interval) SET SCHEMA dispatch;""");
            migrationBuilder.Sql("""ALTER FUNCTION messaging.can_rescue_file(uuid,uuid) SET SCHEMA dispatch;""");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION dispatch.route_files(uuid[],uuid,interval), dispatch.can_rescue_file(uuid,uuid) FROM mt_app;""");

            // Bloquear las filas por ID antes de leer el historial. Una segunda entrega concurrente
            // ve los vínculos del primer commit. Cada grupo conserva su generación y revisión.
            migrationBuilder.Sql("CREATE FUNCTION messaging.route_files(ids uuid[], scope_id uuid, delay interval) " +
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
                "  WITH classified AS MATERIALIZED ( " +
                "    SELECT f.id,f.retries,h.revision,h.route_generation,h.tenant_id,h.contract,h.status, " +
                "           h.revision IS NULL AND (NOT route.rabbit OR f.retries>0) AS use_legacy " +
                "    FROM unnest(locked_ids,attempts) f(id,retries) LEFT JOIN LATERAL ( " +
                "      SELECT * FROM dispatch.file_history WHERE origin=route.origin AND file_id=f.id ORDER BY revision DESC LIMIT 1 " +
                "    ) h ON true " +
                "  ), batches AS MATERIALIZED ( " +
                "    SELECT gen_random_uuid() AS batch_id,array_agg(id ORDER BY id) AS members, " +
                "           retries+1 AS rev,coalesce(route_generation,route.generation) AS generation " +
                "    FROM classified WHERE NOT use_legacy AND (revision IS NULL OR (status='failed' AND retries+1>revision)) " +
                "    GROUP BY retries,coalesce(route_generation,route.generation) " +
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
            migrationBuilder.Sql("CREATE FUNCTION messaging.can_rescue_file(file_id uuid, scope_id uuid) " +
                "RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "  SELECT $2 IS NOT DISTINCT FROM nullif(current_setting('app.tenant_id',true),'')::uuid " +
                "    AND NOT EXISTS ( " +
                "      SELECT FROM ( " +
                "        SELECT h.contract,h.status FROM dispatch.routes r JOIN dispatch.file_history h USING(origin) " +
                "        WHERE r.family='files' AND h.file_id=$1 AND h.tenant_id IS NOT DISTINCT FROM $2 " +
                "        ORDER BY h.revision DESC LIMIT 1 " +
                "      ) latest WHERE contract<>'files.delete-stored-files' OR status IS DISTINCT FROM 'failed' " +
                "    ) " +
                "$$;");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION messaging.route_files(uuid[],uuid,interval), messaging.can_rescue_file(uuid,uuid) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION messaging.route_files(uuid[],uuid,interval), messaging.can_rescue_file(uuid,uuid) TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE dispatch.dispatch_events, dispatch.file_members IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM dispatch.file_members) OR EXISTS (SELECT FROM dispatch.dispatch_events WHERE file_count IS NOT NULL) THEN RAISE EXCEPTION 'Cannot drop file batch history'; END IF; END $$;""");
            migrationBuilder.Sql("""DROP FUNCTION messaging.route_files(uuid[],uuid,interval), messaging.can_rescue_file(uuid,uuid);""");
            migrationBuilder.Sql("""ALTER FUNCTION dispatch.route_files(uuid[],uuid,interval) SET SCHEMA messaging;""");
            migrationBuilder.Sql("""ALTER FUNCTION dispatch.can_rescue_file(uuid,uuid) SET SCHEMA messaging;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION messaging.route_files(uuid[],uuid,interval), messaging.can_rescue_file(uuid,uuid) TO mt_app;""");
            migrationBuilder.Sql("""DROP VIEW dispatch.file_history;""");
            migrationBuilder.DropTable(name: "file_members", schema: "dispatch");
            migrationBuilder.DropColumn(name: "file_count", schema: "dispatch", table: "dispatch_events");
        }
    }
}
