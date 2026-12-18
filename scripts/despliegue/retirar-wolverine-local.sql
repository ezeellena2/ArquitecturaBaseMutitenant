-- Solo en desarrollo, con la API detenida y respaldo restaurado en una copia de prueba.
-- Una transacción. No toca las funciones, el esquema messaging ni las tablas de dispatch.
DO $retire$
DECLARE
    names text[] := ARRAY[
        'agent_restrictions', 'control_queue', 'dead_letter_history', 'dead_letters',
        'incoming_envelopes', 'node_assignments', 'node_records', 'nodes', 'outgoing_envelopes'
    ];
    family text;
    item text;
    targets text;
    occupied boolean;
BEGIN
    PERFORM set_config('lock_timeout','2s',true);
    FOREACH family IN ARRAY ARRAY['assistant','files','formpublications','forms','outbox',
        'whatsapp','whatsappassistant','whatsappinbound','whatsapptranscription','work']
    LOOP
        names := names || ARRAY['queue_' || family, 'queue_' || family || '_scheduled'];
    END LOOP;
    SELECT string_agg(format('messaging.%I','wolverine_' || name), ', ' ORDER BY name)
        INTO targets FROM unnest(names) AS t(name);
    EXECUTE 'LOCK TABLE ' || targets || ' IN ACCESS EXCLUSIVE MODE NOWAIT';
    IF EXISTS (SELECT FROM pg_tables WHERE schemaname='messaging' AND left(tablename,10)='wolverine_'
               AND NOT (substr(tablename,11)=ANY(names))) THEN
        RAISE EXCEPTION 'Unexpected historical table';
    END IF;
    FOREACH item IN ARRAY names LOOP
        -- El registro de nodos es histórico. No se descartan sobres, fallos ni trabajos aplazados.
        IF item = 'node_records' THEN CONTINUE; END IF;
        EXECUTE format('SELECT EXISTS (SELECT FROM messaging.%I)', 'wolverine_' || item) INTO occupied;
        IF occupied THEN RAISE EXCEPTION 'Historical table is not empty: %', item; END IF;
    END LOOP;
    EXECUTE 'DROP TABLE ' || targets || ' RESTRICT';
END
$retire$;
