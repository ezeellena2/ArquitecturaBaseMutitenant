using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class FileDispatchRoute : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.CreateTable(
                name: "routes", schema: "dispatch",
                columns: t => new
                {
                    family = t.Column<string>(nullable: false),
                    generation = t.Column<long>(nullable: false),
                    rabbit = t.Column<bool>(nullable: false),
                    origin = t.Column<string>(nullable: true)
                },
                constraints: t =>
                {
                    t.PrimaryKey("pk_dispatch_routes", x => x.family);
                    t.ForeignKey("fk_dispatch_routes_owner", x => x.origin, principalSchema: "dispatch", principalTable: "dispatch_owner", principalColumn: "origin");
                    t.CheckConstraint("ck_dispatch_route", "generation > 0 AND (NOT rabbit OR origin IS NOT NULL)");
                });
            migrationBuilder.AddColumn<long>(name: "route_generation", schema: "dispatch", table: "dispatch_events", nullable: true);
            migrationBuilder.Sql("""REVOKE ALL ON dispatch.routes FROM PUBLIC, mt_app;""");
            migrationBuilder.Sql("""INSERT INTO dispatch.routes(family,generation,rabbit) VALUES ('files',1,false);""");

            // La vuelta cambia el dueño de encargos nuevos. El origen queda fijado para los reintentos anteriores.
            migrationBuilder.Sql("CREATE FUNCTION dispatch.check_route_change() RETURNS trigger LANGUAGE plpgsql SET search_path=pg_catalog,pg_temp AS $$ " +
                "BEGIN IF NEW.family<>OLD.family OR NEW.generation<>OLD.generation+1 OR NEW.rabbit=OLD.rabbit " +
                "OR (OLD.origin IS NOT NULL AND NEW.origin IS DISTINCT FROM OLD.origin) THEN RAISE EXCEPTION 'Invalid route transition'; END IF; RETURN NEW; END $$;");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION dispatch.check_route_change() FROM PUBLIC, mt_app;""");
            migrationBuilder.Sql("""CREATE TRIGGER route_change BEFORE UPDATE ON dispatch.routes FOR EACH ROW EXECUTE FUNCTION dispatch.check_route_change();""");

            // Un lote al entrar. En RabbitMQ cada archivo tiene identidad y revisiones propias, incluso tras un fallo parcial.
            // El rescate de una liberación sin historial de RabbitMQ pertenece al productor anterior.
            migrationBuilder.Sql("CREATE FUNCTION messaging.route_files(ids uuid[], scope_id uuid, delay interval) " +
                "RETURNS uuid[] LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "DECLARE route dispatch.routes%ROWTYPE; legacy uuid[]; matched int; " +
                "BEGIN " +
                "  IF scope_id IS DISTINCT FROM nullif(current_setting('app.tenant_id', true),'')::uuid " +
                "     OR scope_id = '00000000-0000-0000-0000-000000000000'::uuid " +
                "     OR ids IS NULL OR cardinality(ids) NOT BETWEEN 1 AND 100 OR array_ndims(ids) <> 1 " +
                "     OR array_position(ids,NULL) IS NOT NULL OR delay IS NULL OR delay < interval '0' " +
                "  THEN RAISE EXCEPTION 'Invalid file delivery'; END IF; " +
                "  SELECT * INTO STRICT route FROM dispatch.routes WHERE family='files' FOR SHARE; " +
                "  IF route.origin IS NULL THEN RETURN ids; END IF; " +
                "  WITH files AS ( " +
                "    SELECT \"Id\" AS id, \"CleanupAttempts\" AS retries FROM platform.\"PlatformStoredFiles\" " +
                "    WHERE scope_id IS NULL AND \"Id\"=ANY(ids) AND \"ReleasedAtUtc\" IS NOT NULL " +
                "    UNION ALL " +
                "    SELECT \"Id\", \"CleanupAttempts\" FROM tenant.\"StoredFiles\" " +
                "    WHERE \"TenantId\"=scope_id AND \"Id\"=ANY(ids) AND \"ReleasedAtUtc\" IS NOT NULL " +
                "  ), classified AS MATERIALIZED ( " +
                "    SELECT f.id, f.retries, prev.revision, prev.route_generation, prev.tenant_id, prev.contract, prev.status, " +
                "           prev.revision IS NULL AND (NOT route.rabbit OR f.retries>0) AS use_legacy " +
                "    FROM files f LEFT JOIN LATERAL ( " +
                "      SELECT e.revision,e.route_generation,e.tenant_id,e.contract,s.status " +
                "      FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects s USING(origin,effect_key,revision) " +
                "      WHERE e.origin=route.origin AND e.effect_key=f.id ORDER BY e.revision DESC LIMIT 1 " +
                "    ) prev ON true " +
                "  ), emitted AS ( " +
                "    INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,queue,payload,tenant_id,delivery_at,route_generation) " +
                "    SELECT gen_random_uuid(),route.origin,id,retries+1,'files.delete-stored-files',1,'files', " +
                "      convert_to(jsonb_build_object('TenantId',scope_id,'FileIds',ARRAY[id])::text,'UTF8'), " +
                "      scope_id,CASE WHEN delay>interval '0' THEN clock_timestamp()+delay END,coalesce(route_generation,route.generation) " +
                "    FROM classified WHERE NOT use_legacy AND (revision IS NULL OR (status='failed' AND retries+1>revision)) " +
                "    ORDER BY id ON CONFLICT (origin,effect_key,revision) DO NOTHING " +
                "  ) " +
                "  SELECT count(*) FILTER (WHERE revision IS NULL OR (tenant_id IS NOT DISTINCT FROM scope_id AND contract='files.delete-stored-files')), " +
                "         coalesce(array_agg(id ORDER BY id) FILTER (WHERE use_legacy),ARRAY[]::uuid[]) " +
                "    INTO matched,legacy FROM classified; " +
                "  IF matched <> cardinality(ids) THEN RAISE EXCEPTION 'Invalid released files'; END IF; " +
                "  RETURN legacy; " +
                "END $$;");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION messaging.route_files(uuid[],uuid,interval) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION messaging.route_files(uuid[],uuid,interval) TO mt_app;""");

            // No consumir el presupuesto de rescates de un evento en vuelo, diferido o con resultado incierto.
            migrationBuilder.Sql("CREATE FUNCTION messaging.can_rescue_file(file_id uuid, scope_id uuid) " +
                "RETURNS boolean LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "  SELECT scope_id IS NOT DISTINCT FROM nullif(current_setting('app.tenant_id', true),'')::uuid " +
                "    AND NOT EXISTS ( " +
                "      SELECT FROM ( " +
                "        SELECT e.contract,s.status " +
                "        FROM dispatch.routes r JOIN dispatch.dispatch_events e ON e.origin=r.origin " +
                "        LEFT JOIN dispatch.dispatch_effects s ON s.origin=e.origin AND s.effect_key=e.effect_key AND s.revision=e.revision " +
                "        WHERE r.family='files' AND e.effect_key=file_id AND e.tenant_id IS NOT DISTINCT FROM scope_id " +
                "        ORDER BY e.revision DESC LIMIT 1 " +
                "      ) latest WHERE contract<>'files.delete-stored-files' OR status IS DISTINCT FROM 'failed' " +
                "    ) " +
                "$$;");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION messaging.can_rescue_file(uuid,uuid) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION messaging.can_rescue_file(uuid,uuid) TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""LOCK TABLE dispatch.routes, dispatch.dispatch_events IN ACCESS EXCLUSIVE MODE;""");
            migrationBuilder.Sql("""DO $$ BEGIN IF EXISTS (SELECT FROM dispatch.routes WHERE family<>'files' OR generation<>1 OR rabbit OR origin IS NOT NULL) OR EXISTS (SELECT FROM dispatch.dispatch_events WHERE route_generation IS NOT NULL) THEN RAISE EXCEPTION 'Cannot drop file routing history'; END IF; END $$;""");
            migrationBuilder.Sql("""DROP FUNCTION messaging.can_rescue_file(uuid,uuid); DROP FUNCTION messaging.route_files(uuid[],uuid,interval);""");
            migrationBuilder.DropColumn(name: "route_generation", schema: "dispatch", table: "dispatch_events");
            migrationBuilder.DropTable(name: "routes", schema: "dispatch");
            migrationBuilder.Sql("""DROP FUNCTION dispatch.check_route_change();""");
        }
    }
}
