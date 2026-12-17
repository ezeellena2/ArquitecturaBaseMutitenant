-- Una orden revisada por familia y transacción. Para files usar cambiar-ruta-archivos.sql.
-- El inventario manual debe incluir los dos transportes y las reservas de negocio.
DO $cutover$
DECLARE
    request record;
BEGIN
    PERFORM set_config('lock_timeout', '2s', true);
    SELECT db, origin, lineage_id, family, generation, target
      INTO STRICT request FROM pg_temp.queue_cutover;

    -- En Aspire las API pueden haber omitido esta escucha al arrancar. Cada sesión de publicación
    -- protege sus familias, incluida la del suplente. Detener esas copias antes de volver.
    IF request.origin = 'local' AND request.target = 'wolverine' THEN
        IF NOT pg_try_advisory_xact_lock(hashtextextended('dispatch:local:retired:' || request.family,0)) THEN
            RAISE EXCEPTION 'Stop local replicas with retired Wolverine listeners before rollback';
        END IF;
    END IF;

    UPDATE dispatch.routes AS r
       SET generation = r.generation + 1,
           rabbit = (request.target = 'rabbitmq'),
           origin = o.origin
      FROM dispatch.dispatch_owner AS o
     WHERE current_database() = request.db
       AND r.family = request.family AND r.family <> 'files'
       AND o.origin = request.origin AND o.lineage_id = request.lineage_id
       AND (r.origin IS NULL OR r.origin = o.origin)
       AND r.generation = request.generation
       AND ((request.target = 'rabbitmq' AND NOT r.rabbit)
         OR (request.target = 'wolverine' AND r.rabbit));

    IF NOT FOUND THEN
        RAISE EXCEPTION 'Invalid queue, target, origin, lineage, database or generation';
    END IF;
END
$cutover$;
