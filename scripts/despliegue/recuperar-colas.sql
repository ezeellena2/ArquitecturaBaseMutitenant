-- Pérdida confirmada de un broker. Usar el inventario revisado y los procesos detenidos.
-- El procedimiento para archivos es independiente. Ver docs/despliegue/base-de-datos.md.
DO $recovery$
DECLARE
    source_name text;
    expected integer;
    recovered integer;
BEGIN
    PERFORM set_config('lock_timeout','2s',true);
    SELECT min(origin), count(*) INTO source_name, expected FROM pg_temp.queue_recovery;
    IF expected NOT BETWEEN 1 AND 100 OR source_name IS NULL OR
       NOT pg_try_advisory_xact_lock(hashtextextended('dispatch-online:' || source_name, 0)) OR
       NOT pg_try_advisory_xact_lock(hashtextextended('dispatch:' || source_name,0)) THEN
        RAISE EXCEPTION 'Invalid manifest or publisher still active';
    END IF;

    PERFORM 1 FROM dispatch.dispatch_owner WHERE origin=source_name FOR UPDATE NOWAIT;
    PERFORM 1 FROM dispatch.routes WHERE origin=source_name
        AND family IN (SELECT queue FROM pg_temp.queue_recovery) ORDER BY family FOR UPDATE NOWAIT;
    LOCK TABLE dispatch.dispatch_effects IN SHARE MODE NOWAIT;

    -- Las versiones de fila también invalidan un inventario anterior a otra publicación o reserva.
    -- El lector del transporte revalida el contrato y respeta delivery_at, not_before e intentos.
    WITH candidates AS (
        SELECT e.event_id
        FROM pg_temp.queue_recovery i
        JOIN dispatch.dispatch_owner o ON o.origin=i.origin AND o.lineage_id=i.lineage_id AND o.generation=i.generation
        JOIN dispatch.routes r ON r.origin=i.origin AND r.family=i.queue AND r.generation=i.route_version
        JOIN dispatch.dispatch_events e ON e.origin=i.origin AND e.event_id=i.event_id
        LEFT JOIN dispatch.dispatch_effects f ON f.origin=e.origin AND f.effect_key=e.effect_key AND f.revision=e.revision
        WHERE i.db=current_database() AND i.origin=source_name AND NOT r.rabbit
          AND e.queue=i.queue AND e.contract=i.contract AND e.tenant_id IS NOT DISTINCT FROM i.tenant_id
          AND e.xmin::text=i.event_version AND f.xmin::text IS NOT DISTINCT FROM i.effect_version
          AND e.effect_key=e.event_id AND e.revision=1 AND e.contract_version=1 AND e.file_count IS NULL
          AND e.route_generation<r.generation AND e.published_at IS NOT NULL AND NOT e.quarantined
          AND e.published_by<=o.generation AND e.attempts>0
          AND NOT EXISTS (SELECT FROM dispatch.dispatch_events other
              WHERE other.origin=e.origin AND other.effect_key=e.effect_key AND other.revision<>e.revision)
          AND (e.queue IN ('forms','formpublications','whatsapp','whatsappassistant','whatsapptranscription',
                          'work','assistant','outbox','whatsappinbound','helpdesk')
               OR (e.queue='files' AND e.contract IN ('assistant.delete-released-files','identity.prepare-data-export')))
          AND e.contract <> 'files.delete-stored-files'
          AND ((e.contract='helpdesk.sync-requests' AND e.queue='helpdesk' AND e.tenant_id IS NOT NULL)
               OR (e.contract<>'helpdesk.sync-requests' AND e.queue<>'helpdesk'))
          AND (e.contract <> 'whatsapp.trigger-broadcast' OR (e.queue='whatsapp' AND e.tenant_id IS NOT NULL))
          AND (e.contract NOT IN ('whatsapp.sync-templates','whatsapp.check-flow-deprecation') OR e.queue='whatsapp')
          AND (e.contract <> 'whatsapp.check-broadcasts' OR (e.queue='whatsapp' AND e.tenant_id IS NOT NULL))
          AND (e.contract <> 'whatsapp.recheck-broadcasts' OR (e.queue='whatsapp' AND e.tenant_id IS NULL))
          AND (e.contract NOT IN ('whatsapp.ask-person-question','whatsapp.deliver-person-answer','whatsapp.save-assistant-action')
               OR (e.queue='whatsappassistant' AND e.tenant_id IS NOT NULL))
          AND (e.contract <> 'whatsapp.resume-person-question' OR (e.queue='whatsappassistant' AND e.tenant_id IS NULL))
          AND (e.contract <> 'identity.prepare-data-export' OR (e.queue='files' AND e.tenant_id IS NULL))
          AND (e.contract NOT IN ('identity.notify-account-recovery','identity.process-account-deletion',
                    'identity.expire-data-export','assistant.recheck-budget-alerts','whatsapp.recheck-waiting-notices',
                    'platform.apply-scheduled-jobs')
               OR (e.queue='work' AND e.tenant_id IS NULL))
          AND f.first_unknown_at IS NULL
          AND (f.status IS NULL OR (f.tenant_id IS NOT DISTINCT FROM e.tenant_id AND (
              f.status='ready' OR (f.status='sending' AND f.lease_expires_at<=statement_timestamp()
                AND e.contract IN ('identity.notify-account-recovery','messaging.drain-outbox','whatsapp.drain-inbound','forms.execute-action',
                    'helpdesk.sync-requests','whatsapp.download-chat-media','whatsapp.copy-form-action-notices','whatsapp.trigger-broadcast',
                    'whatsapp.run-assistant-turns','whatsapp.transcribe-chat-audios',
                    -- Contratos Retry y RetryThenClose de DispatchReceiver.CanRepeat.
                    'forms.resume-activation','forms.prepare-published-document-rereads','forms.auto-load-document',
                    'forms.read-document','forms.extract-document','assistant.transcribe-audio',
                    'whatsapp.prepare-form-document','whatsapp.resend-lost-flow-reply','whatsapp.sync-templates',
                    'whatsapp.check-flow-deprecation','whatsapp.check-waiting-notices','assistant.recheck-budget-alerts',
                    'whatsapp.recheck-waiting-notices','identity.process-account-deletion','invitations.check-expiries',
                    'identity.prepare-data-export','identity.expire-data-export','platform.apply-scheduled-jobs',
                    'whatsapp.check-broadcasts','whatsapp.recheck-broadcasts',
                    'whatsapp.ask-person-question','whatsapp.deliver-person-answer','whatsapp.resume-person-question','whatsapp.save-assistant-action',
                    'integrations.check-credential-expiries','assistant.delete-released-files')))))
        FOR UPDATE OF e NOWAIT
    )
    UPDATE dispatch.dispatch_events e SET published_at=NULL,published_by=NULL
    FROM candidates c WHERE e.event_id=c.event_id;
    GET DIAGNOSTICS recovered = ROW_COUNT;
    IF recovered<>expected THEN
        RAISE EXCEPTION 'Manifest contains duplicate, stale, closed or ineligible queue events';
    END IF;
    RAISE NOTICE 'Reopened % queue events', recovered;
END
$recovery$;
