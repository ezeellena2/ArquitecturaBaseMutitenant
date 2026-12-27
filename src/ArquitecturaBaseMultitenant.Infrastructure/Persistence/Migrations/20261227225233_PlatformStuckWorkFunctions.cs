using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformStuckWorkFunctions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS dispatch.ix_stuck_unpublished;""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY ix_stuck_unpublished ON dispatch.dispatch_events ((coalesce(delivery_at,inserted_at))) WHERE published_at IS NULL;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS dispatch.ix_stuck_replacement;""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY ix_stuck_replacement ON dispatch.dispatch_events (contract,fairness_key,inserted_at DESC);""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS dispatch.ix_stuck_effects;""", suppressTransaction: true);
            migrationBuilder.Sql("""CREATE INDEX CONCURRENTLY ix_stuck_effects ON dispatch.dispatch_effects (origin,effect_key,revision) WHERE status<>'done';""", suppressTransaction: true);
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");

            // Cargar el histórico una sola vez, después de confirmar los triggers de la migración previa.
            // El cruce con los efectos también se verifica en la lectura por las tomas concurrentes.
            migrationBuilder.Sql("INSERT INTO dispatch.unclaimed_events (origin,effect_key,revision) " +
                "SELECT e.origin,e.effect_key,e.revision FROM dispatch.dispatch_events e " +
                "WHERE e.published_at IS NOT NULL AND NOT EXISTS ( " +
                "    SELECT FROM dispatch.dispatch_effects f " +
                "    WHERE (f.origin,f.effect_key,f.revision)=(e.origin,e.effect_key,e.revision) " +
                ") ON CONFLICT DO NOTHING; ");
            migrationBuilder.Sql("DELETE FROM dispatch.unclaimed_events u USING dispatch.dispatch_effects f " +
                "WHERE (f.origin,f.effect_key,f.revision)=(u.origin,u.effect_key,u.revision); ");

            // El índice ix_dispatch_work_signal solo comprende los dos contratos previos, cuyo resultado se conserva.
            migrationBuilder.Sql("CREATE OR REPLACE FUNCTION dispatch.work_id(identity_name text, body bytea) RETURNS uuid " +
                "LANGUAGE plpgsql IMMUTABLE STRICT SET search_path = pg_catalog, pg_temp AS $$ " +
                "BEGIN " +
                "RETURN (convert_from(body, 'UTF8')::jsonb ->> CASE identity_name " +
                "WHEN 'assistant.execute-turn' THEN 'TurnId' " +
                "WHEN 'forms.execute-publication' THEN 'PublicationId' " +
                "WHEN 'whatsapp.trigger-broadcast' THEN 'BroadcastId' " +
                "END)::uuid; " +
                "EXCEPTION WHEN data_exception THEN " +
                "RETURN NULL; " +
                "END $$;");

            // La señal vence cuando le tocaba salir. Para decidir si se rehízo agrupamos solo los contratos y alcances pendientes.
            migrationBuilder.Sql("CREATE FUNCTION messaging.read_stuck_work( " +
                "    now_utc timestamptz, window_start timestamptz, publish_before timestamptz, claim_before timestamptz, " +
                "    expired_before timestamptz, catalog jsonb, cap integer) " +
                "RETURNS TABLE(contract text, queue text, kind text, items integer, organizations integer, since_utc timestamptz, older boolean) " +
                "LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "BEGIN " +
                "    IF nullif(current_setting('app.tenant_id',true),'') IS NOT NULL THEN " +
                "        RAISE insufficient_privilege USING MESSAGE='Platform scope required'; " +
                "    END IF; " +
                "    RETURN QUERY " +
                "    WITH candidates AS ( " +
                "        SELECT e.event_id, CASE " +
                "            WHEN e.quarantined THEN 'unreadable' " +
                "            WHEN e.retry_at > now_utc THEN 'retrying' " +
                "            WHEN coalesce(e.delivery_at,e.inserted_at) < publish_before THEN 'unpublished' " +
                "        END AS problem " +
                "        FROM dispatch.dispatch_events e " +
                "        WHERE e.published_at IS NULL AND coalesce(e.delivery_at,e.inserted_at) <= now_utc " +
                "        AND NOT EXISTS (SELECT FROM dispatch.dispatch_effects f " +
                "            WHERE (f.origin,f.effect_key,f.revision)=(e.origin,e.effect_key,e.revision)) " +
                "        UNION ALL " +
                "        SELECT e.event_id, 'unclaimed' " +
                "        FROM dispatch.unclaimed_events u " +
                "        JOIN dispatch.dispatch_events e USING(origin,effect_key,revision) " +
                "        WHERE e.published_at IS NOT NULL AND coalesce(e.delivery_at,e.inserted_at) < claim_before " +
                "        AND NOT EXISTS (SELECT FROM dispatch.dispatch_effects f " +
                "            WHERE (f.origin,f.effect_key,f.revision)=(e.origin,e.effect_key,e.revision)) " +
                "        AND coalesce(e.delivery_at,e.inserted_at) < " +
                "            claim_before - make_interval(secs => coalesce((catalog->e.contract->>'timeout')::integer,0)) " +
                "        UNION ALL " +
                "        SELECT e.event_id, CASE " +
                "            WHEN f.status='failed' THEN 'exhausted' " +
                "            WHEN f.status='review' THEN 'uncertain' " +
                "            WHEN f.status='sending' AND f.lease_expires_at < expired_before THEN 'interrupted' " +
                "            WHEN f.status='ready' THEN CASE " +
                "                WHEN greatest(coalesce(e.delivery_at,e.inserted_at),f.not_before) < " +
                "                    claim_before - make_interval(secs => coalesce((catalog->e.contract->>'timeout')::integer,0)) THEN 'unclaimed' " +
                "                WHEN f.attempts>0 OR f.not_before IS NOT NULL THEN 'retrying' " +
                "            END " +
                "        END " +
                "        FROM dispatch.dispatch_effects f JOIN dispatch.dispatch_events e USING(origin,effect_key,revision) " +
                "        WHERE f.status<>'done' AND coalesce(e.delivery_at,e.inserted_at) <= now_utc " +
                "    ), issues AS MATERIALIZED ( " +
                "        SELECT e.contract,e.queue,e.tenant_id,e.fairness_key,e.inserted_at,c.problem,coalesce(e.delivery_at,e.inserted_at) AS due, " +
                "            catalog->e.contract->>'resolution' AS resolution, " +
                "            CASE WHEN catalog->e.contract->>'resolution' IN ('SameWork','SameSubject') " +
                "                THEN dispatch.work_id(e.contract,e.payload) END AS subject, " +
                "            coalesce(catalog->e.contract->>'function','other') AS function_key " +
                "        FROM candidates c JOIN dispatch.dispatch_events e ON e.event_id=c.event_id " +
                "        WHERE c.problem IS NOT NULL " +
                "        AND (e.tenant_id IS NULL OR catalog->e.contract->>'feature' IS NULL OR EXISTS ( " +
                "            SELECT FROM platform.\"Tenants\" t WHERE t.\"Id\"=e.tenant_id AND t.\"Status\"='Active' " +
                "            AND (EXISTS (SELECT FROM platform.\"TenantFeatures\" f " +
                "                WHERE f.\"TenantId\"=t.\"Id\" AND f.\"FeatureKey\"=catalog->e.contract->>'feature' AND f.\"Enabled\" " +
                "                AND (f.\"ExpiresAtUtc\" IS NULL OR f.\"ExpiresAtUtc\">now_utc)) " +
                "                OR ((catalog->e.contract->>'defaultEnabled')::boolean AND NOT EXISTS ( " +
                "                    SELECT FROM platform.\"TenantFeatures\" any_grant " +
                "                    WHERE any_grant.\"TenantId\"=t.\"Id\" AND any_grant.\"FeatureKey\"=catalog->e.contract->>'feature'))) " +
                "        )) " +
                "        AND NOT EXISTS ( " +
                "            SELECT FROM dispatch.dispatch_effects newer " +
                "            WHERE newer.origin=e.origin AND newer.effect_key=e.effect_key AND newer.revision>e.revision " +
                "                AND newer.status='done' AND newer.tenant_id IS NOT DISTINCT FROM e.tenant_id " +
                "        ) " +
                "        AND CASE WHEN catalog->e.contract->>'resolution'='FilesReleased' THEN EXISTS ( " +
                "                SELECT FROM ( " +
                "                    SELECT e.effect_key AS file_id WHERE e.file_count IS NULL " +
                "                    UNION ALL " +
                "                    SELECT m.file_id FROM dispatch.file_members m WHERE m.event_id=e.event_id " +
                "                ) batch " +
                "                WHERE CASE WHEN e.tenant_id IS NULL THEN EXISTS ( " +
                "                    SELECT FROM platform.\"PlatformStoredFiles\" pf WHERE pf.\"Id\"=batch.file_id " +
                "                ) ELSE EXISTS ( " +
                "                    SELECT FROM tenant.\"StoredFiles\" tf WHERE tf.\"TenantId\"=e.tenant_id AND tf.\"Id\"=batch.file_id " +
                "                ) END " +
                "            ) " +
                "            ELSE true " +
                "        END " +
                "    ), sought AS ( " +
                "        SELECT DISTINCT i.contract,i.fairness_key,i.resolution,i.subject " +
                "        FROM issues i WHERE i.resolution IN ('LaterByOrganization','SameWork','SameSubject') " +
                "    ), completed AS ( " +
                "        SELECT s.contract,s.fairness_key,s.subject,last_done.latest " +
                "        FROM sought s CROSS JOIN LATERAL ( " +
                "            SELECT n.inserted_at AS latest FROM dispatch.dispatch_events n " +
                "            JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision) " +
                "            WHERE n.contract=s.contract AND n.fairness_key=s.fairness_key " +
                "            AND f.status='done' AND f.tenant_id IS NOT DISTINCT FROM n.tenant_id " +
                "            AND (s.resolution='LaterByOrganization' OR dispatch.work_id(n.contract,n.payload)=s.subject) " +
                "            ORDER BY n.inserted_at DESC LIMIT 1 " +
                "        ) last_done " +
                "    ), pending AS MATERIALIZED ( " +
                "        SELECT i.* FROM issues i WHERE NOT EXISTS ( " +
                "            SELECT FROM completed d WHERE d.contract=i.contract AND d.fairness_key=i.fairness_key " +
                "                AND (i.resolution='SameWork' OR d.latest>i.inserted_at) " +
                "                AND (i.resolution='LaterByOrganization' OR d.subject=i.subject) " +
                "        ) " +
                "    ), scopes AS ( " +
                "        SELECT p.function_key, CASE WHEN count(p.tenant_id)=count(*) THEN " +
                "            least(count(DISTINCT p.tenant_id),cap+1)::integer END AS total " +
                "        FROM pending p WHERE p.due>=window_start GROUP BY p.function_key " +
                "    ) " +
                "    SELECT p.contract,p.queue,p.problem,least(count(*),cap+1)::integer,s.total,min(p.due),p.due<window_start " +
                "    FROM pending p LEFT JOIN scopes s ON s.function_key=p.function_key " +
                "    GROUP BY p.contract,p.queue,p.problem,s.total,p.due<window_start; " +
                "END $$;");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION messaging.read_stuck_work(timestamptz,timestamptz,timestamptz,timestamptz,timestamptz,jsonb,integer) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION messaging.read_stuck_work(timestamptz,timestamptz,timestamptz,timestamptz,timestamptz,jsonb,integer) TO mt_app;""");

            // stored_file_cleanup_discovery le permite a mt_owner leer únicamente los archivos liberados de cada organización.
            migrationBuilder.Sql("CREATE FUNCTION tenant.read_stuck_files(released_before timestamptz, window_start timestamptz, cap integer) " +
                "RETURNS TABLE(items integer, organizations integer, people integer, since_utc timestamptz, older integer) " +
                "LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "BEGIN " +
                "    IF nullif(current_setting('app.tenant_id',true),'') IS NOT NULL THEN " +
                "        RAISE insufficient_privilege USING MESSAGE='Platform scope required'; " +
                "    END IF; " +
                "    RETURN QUERY " +
                "    WITH released AS ( " +
                "        SELECT f.\"TenantId\" AS scope,f.\"ReleasedAtUtc\" AS due " +
                "        FROM tenant.\"StoredFiles\" f WHERE f.\"ReleasedAtUtc\"<released_before " +
                "        UNION ALL " +
                "        SELECT NULL::uuid,f.\"ReleasedAtUtc\" " +
                "        FROM platform.\"PlatformStoredFiles\" f WHERE f.\"ReleasedAtUtc\"<released_before " +
                "    ) " +
                "    SELECT least(count(*) FILTER (WHERE due>=window_start),cap+1)::integer, " +
                "        least(count(DISTINCT scope) FILTER (WHERE due>=window_start),cap+1)::integer, " +
                "        NULL::integer,min(due) FILTER (WHERE due>=window_start), " +
                "        least(count(*) FILTER (WHERE due<window_start),cap+1)::integer " +
                "    FROM released; " +
                "END $$;");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION tenant.read_stuck_files(timestamptz,timestamptz,integer) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION tenant.read_stuck_files(timestamptz,timestamptz,integer) TO mt_app;""");

            // Reutilizamos whatsapp_broadcast_discovery. El criterio de WithModule se comprueba para ambos valores de entrada.
            migrationBuilder.Sql("CREATE FUNCTION tenant.read_stuck_broadcasts(now_utc timestamptz, window_start timestamptz, cap integer, default_enabled boolean) " +
                "RETURNS TABLE(items integer, organizations integer, people integer, since_utc timestamptz, older integer) " +
                "LANGUAGE plpgsql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$ " +
                "BEGIN " +
                "    IF nullif(current_setting('app.tenant_id',true),'') IS NOT NULL THEN " +
                "        RAISE insufficient_privilege USING MESSAGE='Platform scope required'; " +
                "    END IF; " +
                "    IF to_regclass('tenant.\"WhatsAppBroadcasts\"') IS NULL AND to_regclass('tenant.\"WhatsAppBroadcastRecipients\"') IS NULL THEN " +
                "        RETURN QUERY SELECT 0,0,0,NULL::timestamptz,0; " +
                "        RETURN; " +
                "    END IF; " +
                "    RETURN QUERY " +
                "    WITH paused AS ( " +
                "        SELECT b.\"TenantId\" AS scope,b.\"Id\" AS broadcast,coalesce(b.\"PausedAtUtc\",b.\"CreatedAtUtc\") AS due " +
                "        FROM tenant.\"WhatsAppBroadcasts\" b JOIN platform.\"Tenants\" t ON t.\"Id\"=b.\"TenantId\" " +
                "        WHERE b.\"Status\"='Paused' AND t.\"Status\"='Active' " +
                "        AND (EXISTS (SELECT FROM platform.\"TenantFeatures\" f " +
                "            WHERE f.\"TenantId\"=b.\"TenantId\" AND f.\"FeatureKey\"='whatsapp' AND f.\"Enabled\" " +
                "            AND (f.\"ExpiresAtUtc\" IS NULL OR f.\"ExpiresAtUtc\">now_utc)) " +
                "            OR (default_enabled AND NOT EXISTS (SELECT FROM platform.\"TenantFeatures\" any_grant " +
                "                WHERE any_grant.\"TenantId\"=b.\"TenantId\" AND any_grant.\"FeatureKey\"='whatsapp'))) " +
                "    ) " +
                "    SELECT least(count(*) FILTER (WHERE due>=window_start),cap+1)::integer, " +
                "        least(count(DISTINCT scope) FILTER (WHERE due>=window_start),cap+1)::integer, " +
                "        least(coalesce(sum((SELECT count(*) FROM tenant.\"WhatsAppBroadcastRecipients\" r " +
                "            WHERE r.\"TenantId\"=p.scope AND r.\"BroadcastId\"=p.broadcast AND r.\"Status\" IN ('Pending','Queued'))) " +
                "            FILTER (WHERE due>=window_start),0),cap+1)::integer, " +
                "        min(due) FILTER (WHERE due>=window_start), " +
                "        least(count(*) FILTER (WHERE due<window_start),cap+1)::integer " +
                "    FROM paused p; " +
                "END $$;");
            migrationBuilder.Sql("""REVOKE ALL ON FUNCTION tenant.read_stuck_broadcasts(timestamptz,timestamptz,integer,boolean) FROM PUBLIC;""");
            migrationBuilder.Sql("""GRANT EXECUTE ON FUNCTION tenant.read_stuck_broadcasts(timestamptz,timestamptz,integer,boolean) TO mt_app;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS dispatch.ix_stuck_unpublished;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS dispatch.ix_stuck_effects;""", suppressTransaction: true);
            migrationBuilder.Sql("""DROP INDEX CONCURRENTLY IF EXISTS dispatch.ix_stuck_replacement;""", suppressTransaction: true);
            migrationBuilder.Sql("""SET LOCAL lock_timeout = '5s';""");
            migrationBuilder.Sql("""DROP FUNCTION messaging.read_stuck_work(timestamptz,timestamptz,timestamptz,timestamptz,timestamptz,jsonb,integer);""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.read_stuck_files(timestamptz,timestamptz,integer);""");
            migrationBuilder.Sql("""DROP FUNCTION tenant.read_stuck_broadcasts(timestamptz,timestamptz,integer,boolean);""");

            // Recuperar la función de DispatchWorkIdentity sin tocar las entregas ni los cuerpos.
            migrationBuilder.Sql("CREATE OR REPLACE FUNCTION dispatch.work_id(identity_name text, body bytea) RETURNS uuid " +
                "LANGUAGE plpgsql IMMUTABLE STRICT SET search_path = pg_catalog, pg_temp AS $$ " +
                "BEGIN " +
                "RETURN (convert_from(body, 'UTF8')::jsonb ->> CASE identity_name " +
                "WHEN 'assistant.execute-turn' THEN 'TurnId' " +
                "WHEN 'forms.execute-publication' THEN 'PublicationId' " +
                "END)::uuid; " +
                "EXCEPTION WHEN data_exception THEN " +
                "RETURN NULL; " +
                "END $$;");
        }
    }
}
