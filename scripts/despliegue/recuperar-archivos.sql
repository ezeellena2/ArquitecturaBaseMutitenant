-- Solo ante pérdida confirmada del broker de archivos. Ver docs/despliegue/base-de-datos.md.
-- Ejecutar dentro de la transacción del manifiesto y con los publicadores y receptores detenidos.
DO $recovery$
DECLARE
    source_name text;
    expected integer;
    recovered integer;
BEGIN
    PERFORM set_config('lock_timeout', '2s', true);
    SELECT min(origin), count(*) INTO source_name, expected FROM pg_temp.files_to_recover;
    IF expected NOT BETWEEN 1 AND 100 OR source_name IS NULL OR
       NOT pg_try_advisory_xact_lock(hashtextextended('dispatch-online:' || source_name, 0)) OR
       NOT pg_try_advisory_xact_lock(hashtextextended('dispatch:' || source_name, 0)) THEN
        RAISE EXCEPTION 'Invalid manifest or publisher still active';
    END IF;

    -- La ruta de altas debe estar pausada. El linaje y la generación se tomaron del inventario.
    PERFORM 1 FROM dispatch.routes r JOIN dispatch.dispatch_owner o USING (origin)
        WHERE r.family='files' AND NOT r.rabbit AND o.origin=source_name
        FOR UPDATE OF r,o NOWAIT;
    IF NOT FOUND THEN RAISE EXCEPTION 'Stop file routing before recovery'; END IF;

    -- No competir con el cierre de una entrega. Fallar sin esperar si todavía hay un escritor.
    LOCK TABLE dispatch.dispatch_effects IN SHARE MODE NOWAIT;
    WITH candidates AS (
        SELECT e.event_id, e.origin, e.tenant_id, e.revision, e.payload, e.file_count,
            CASE WHEN e.file_count IS NULL THEN ARRAY[e.effect_key] ELSE
                ARRAY(SELECT m.file_id FROM dispatch.file_members m
                      WHERE m.event_id=e.event_id AND m.origin=e.origin AND m.revision=e.revision ORDER BY m.file_id)
            END AS members
        FROM pg_temp.files_to_recover i
        JOIN dispatch.dispatch_owner o USING (origin,lineage_id,generation)
        JOIN dispatch.dispatch_events e USING (origin,event_id)
        LEFT JOIN dispatch.dispatch_effects f USING (origin,effect_key,revision)
        WHERE e.origin=source_name AND e.queue='files' AND e.contract='files.delete-stored-files'
          AND e.contract_version=1 AND e.route_generation IS NOT NULL
          AND NOT e.quarantined AND e.published_at IS NOT NULL
          AND (f.status IS NULL OR (f.tenant_id IS NOT DISTINCT FROM e.tenant_id AND
              (f.status='ready' OR (f.status='sending' AND f.lease_expires_at <= statement_timestamp()))))
        FOR UPDATE OF e NOWAIT
    )
    UPDATE dispatch.dispatch_events e SET published_at=NULL, published_by=NULL
    FROM candidates c
    WHERE e.event_id=c.event_id AND cardinality(c.members)=coalesce(c.file_count,1)
      AND cardinality(c.members) BETWEEN 1 AND 100
      AND c.payload=convert_to(jsonb_build_object('TenantId',c.tenant_id,'FileIds',c.members)::text,'UTF8')
      AND NOT EXISTS (
          SELECT FROM dispatch.file_history h
          WHERE h.origin=c.origin AND h.file_id=ANY(c.members) AND h.revision>c.revision
      );
    GET DIAGNOSTICS recovered = ROW_COUNT;
    IF recovered <> expected THEN
        RAISE EXCEPTION 'Manifest contains duplicate, stale, closed or ineligible file events';
    END IF;
    RAISE NOTICE 'Reopened % file events', recovered;
END
$recovery$;
