-- Operación administrativa de una sola vez. Requiere la autorización para drenar TODOS los canales.
-- El manifiesto, la aprobación y la verificación del efecto se describen en docs/despliegue/base-de-datos.md.
DO $recovery$
DECLARE
    request record;
    replacement uuid;
BEGIN
    PERFORM set_config('lock_timeout','2s',true);
    SELECT * INTO STRICT request FROM pg_temp.outbox_recovery;
    IF request.db IS DISTINCT FROM current_database() OR request.all_channels IS NOT TRUE THEN
        RAISE EXCEPTION 'Wrong database or missing global drain approval';
    END IF;

    -- No se reabre el efecto fallido ni se copia el cuerpo. La referencia nueva es estable por fallo.
    -- Solo el rol de mantenimiento puede insertar eventos directamente en dispatch.
    replacement := substr(encode(sha256(convert_to('outbox-recovery:' || request.event_id::text,'UTF8')),'hex'),1,32)::uuid;
    PERFORM 1 FROM dispatch.routes r
    JOIN dispatch.dispatch_owner o ON o.origin=r.origin
    JOIN dispatch.dispatch_events e ON e.origin=r.origin AND e.queue=r.family
    JOIN dispatch.dispatch_effects f USING (effect_key,revision)
    WHERE r.family='outbox' AND r.rabbit AND r.origin=request.origin AND r.generation=request.route_version
      AND o.lineage_id=request.lineage_id AND o.generation=request.generation
      AND e.event_id=request.event_id AND e.xmin::text=request.event_version
      AND e.route_generation=r.generation AND e.effect_key=e.event_id AND e.revision=1
      AND e.contract='messaging.drain-outbox' AND e.contract_version=1 AND e.tenant_id IS NULL
      AND e.file_count IS NULL AND NOT e.quarantined AND e.published_at IS NOT NULL
      AND NOT EXISTS (SELECT FROM dispatch.dispatch_events newer WHERE newer.origin=e.origin
                      AND newer.effect_key=e.effect_key AND newer.revision>e.revision)
      AND f.origin=e.origin AND f.tenant_id IS NULL AND f.xmin::text=request.effect_version
      AND f.status='failed' AND f.attempts>0 AND f.not_before IS NULL AND f.attempt_token IS NULL
      AND f.lease_expires_at IS NULL AND f.resolved_at IS NOT NULL
    FOR SHARE OF r,o,e,f NOWAIT;
    IF NOT FOUND THEN RAISE EXCEPTION 'Invalid or stale failed drain'; END IF;

    -- El aviso es global. Esta fila acredita que todavía hay una reserva vencida para conciliar.
    PERFORM 1 FROM platform."OutboxMessages" m
    WHERE m."Id"=request.message_id AND m."LeaseId"=request.lease_id AND m."Channel"=request.channel
      AND m."TenantId" IS NOT DISTINCT FROM request.tenant_id
      AND m."Status" IN ('Pending','Failed') AND m."NextAttemptAtUtc"<=clock_timestamp()
      AND m."LeaseExpiresAtUtc"<=clock_timestamp()
    FOR UPDATE NOWAIT;
    IF NOT FOUND THEN RAISE EXCEPTION 'Reservation changed, active or already settled'; END IF;

    INSERT INTO dispatch.dispatch_events(event_id,origin,effect_key,revision,contract,contract_version,
                                         queue,payload,route_generation)
    VALUES (replacement,request.origin,replacement,1,'messaging.drain-outbox',1,
            'outbox',convert_to('{"TenantId":null}','UTF8'),request.route_version);
    RAISE LOG 'Outbox recovery requested by % on %, failed event %, new event %',
        session_user, current_database(), request.event_id, replacement;
    RAISE NOTICE 'New global drain event %', replacement;
END
$recovery$;
