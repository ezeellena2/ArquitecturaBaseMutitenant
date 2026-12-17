-- Dentro de la transacción de pg_temp.file_cutover. Ver docs/despliegue/base-de-datos.md.
-- Solo afecta a nuevas altas. Los encargos anteriores conservan su transporte.
DO $cutover$
DECLARE
    request record;
    next_generation bigint;
BEGIN
    PERFORM set_config('lock_timeout', '2s', true);
    SELECT db, origin, lineage_id, generation, target
    INTO STRICT request FROM pg_temp.file_cutover;

    -- La misma protección que en cambiar-ruta-cola.sql, también para la copia suplente.
    IF request.origin = 'local' AND request.target = 'wolverine' THEN
        IF NOT pg_try_advisory_xact_lock(hashtextextended('dispatch:local:retired:files',0)) THEN
            RAISE EXCEPTION 'Stop local replicas with retired Wolverine listeners before rollback';
        END IF;
    END IF;

    UPDATE dispatch.routes AS r
       SET generation = r.generation + 1,
           rabbit = (request.target = 'rabbitmq'),
           origin = o.origin
      FROM dispatch.dispatch_owner AS o
     WHERE r.family = 'files' AND current_database() = request.db
       AND o.origin = request.origin AND o.lineage_id = request.lineage_id
       AND (r.origin IS NULL OR r.origin = o.origin)
       AND r.generation = request.generation
       AND ((request.target = 'rabbitmq' AND NOT r.rabbit)
         OR (request.target = 'wolverine' AND r.rabbit))
    RETURNING r.generation INTO next_generation;

    IF NOT FOUND THEN
        RAISE EXCEPTION 'Invalid file route target, origin, lineage, database or generation';
    END IF;
    RAISE NOTICE 'File route changed to % at generation %', request.target, next_generation;
END
$cutover$;
