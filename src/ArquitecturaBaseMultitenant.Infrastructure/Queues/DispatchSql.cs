namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Contrato SQL privado del publicador (ADR 0083). El titular conserva el lock del origen por página
/// y avanza el cursor a la última clave procesada, incluso si la página quedó incompleta.
/// </summary>
internal static class DispatchSql
{
    // La sesión ya adquirió el lock del origen y activó LISTEN. Nunca reciclar el linaje al relevar una copia.
    internal const string TakeOwnership = """
        UPDATE dispatch.dispatch_owner SET generation = generation + 1
        WHERE origin = $1 RETURNING lineage_id, generation
        """;

    // Dos recorridos disjuntos por índice, antes y después de la vuelta. Cada paso salta una organización
    // completa. Los reintentos candidatos se acotan por fecha antes de mezclarlos con las altas.
    internal const string SelectPage = """
        WITH RECURSIVE bounds AS (
            SELECT least(64, greatest(1, $3::int)) AS capacity
        ), fresh_keys(k, wrapped, step) AS (
            (SELECT fairness_key, false, 1 FROM dispatch.dispatch_events
             WHERE origin = $1 AND published_at IS NULL AND NOT quarantined AND retry_at IS NULL
               AND fairness_key > $2::uuid ORDER BY fairness_key LIMIT 1)
            UNION ALL
            (SELECT fairness_key, true, 1 FROM dispatch.dispatch_events
             WHERE origin = $1 AND published_at IS NULL AND NOT quarantined AND retry_at IS NULL
               AND fairness_key <= coalesce($2, 'ffffffff-ffff-ffff-ffff-ffffffffffff'::uuid)
             ORDER BY fairness_key LIMIT 1)
            UNION ALL
            SELECT more.k, f.wrapped, f.step + 1
            FROM fresh_keys f CROSS JOIN bounds b CROSS JOIN LATERAL (
                SELECT fairness_key AS k FROM dispatch.dispatch_events
                WHERE origin = $1 AND published_at IS NULL AND NOT quarantined AND retry_at IS NULL
                  AND fairness_key > f.k AND fairness_key <= coalesce(CASE WHEN f.wrapped THEN $2 END, 'ffffffff-ffff-ffff-ffff-ffffffffffff'::uuid)
                ORDER BY fairness_key LIMIT 1
            ) more WHERE f.step < b.capacity
        ), due AS MATERIALIZED (
            SELECT fairness_key, event_id, retry_at FROM dispatch.dispatch_events
            WHERE origin = $1 AND published_at IS NULL AND NOT quarantined AND retry_at <= statement_timestamp()
            ORDER BY retry_at, fairness_key, event_id LIMIT (SELECT capacity FROM bounds)
        ), active AS MATERIALIZED (
            SELECT k FROM (SELECT k FROM fresh_keys UNION SELECT fairness_key FROM due) keys
            ORDER BY k <= $2, k LIMIT (SELECT capacity FROM bounds)
        ), portion AS (
            SELECT (capacity + n - 1) / nullif(n,0) AS quota
            FROM bounds, (SELECT count(*) AS n FROM active) total
        ), candidates AS (
            SELECT a.k, p.event_id, row_number() OVER (PARTITION BY a.k ORDER BY p.ready_at, p.event_id) AS turn
            FROM active a CROSS JOIN LATERAL (
                (SELECT event_id, inserted_at AS ready_at FROM dispatch.dispatch_events
                 WHERE origin = $1 AND published_at IS NULL AND NOT quarantined AND retry_at IS NULL
                   AND fairness_key = a.k
                 ORDER BY inserted_at, event_id LIMIT (SELECT quota FROM portion))
                UNION ALL
                SELECT event_id, retry_at FROM due WHERE fairness_key = a.k
            ) p
        )
        SELECT e.event_id, e.contract, e.queue, e.delivery_at, e.fairness_key
        FROM candidates c JOIN dispatch.dispatch_events e ON e.event_id = c.event_id
        ORDER BY c.turn, c.k <= $2, c.k LIMIT (SELECT capacity FROM bounds)
        """;

    internal const string NextRetry = """
        SELECT min(retry_at) - statement_timestamp() FROM dispatch.dispatch_events
        WHERE origin = $1 AND published_at IS NULL AND NOT quarantined AND retry_at IS NOT NULL
        """;

    // Una sola instantánea para decidir si competir por una página o dormir hasta el primer reintento.
    internal const string NextWork = """
        SELECT CASE WHEN EXISTS (
            SELECT FROM dispatch.dispatch_events
            WHERE origin = $1 AND published_at IS NULL AND NOT quarantined AND retry_at IS NULL
        ) THEN interval '0' ELSE (
        """ + NextRetry + ") END";

    // El llamador compara los IDs devueltos con cada confirmación. Un lote puede quedar cerrado en parte.
    internal const string Save = """
        WITH owned AS MATERIALIZED (
            SELECT generation FROM dispatch.dispatch_owner
            WHERE origin = $1 AND lineage_id = $2 AND generation = $3
            ORDER BY origin FOR SHARE
        )
        UPDATE dispatch.dispatch_events e SET
            published_at = CASE WHEN r.state = 'ok' THEN clock_timestamp() END,
            published_by = CASE WHEN r.state = 'ok' THEN owned.generation END,
            attempts = e.attempts + 1, last_error = nullif(r.state, 'ok'),
            quarantined = r.state = 'invalid',
            retry_at = CASE WHEN r.state = 'retry' THEN clock_timestamp() +
                least(60, 5 << least(4, e.attempts)) * interval '1 second' END
        FROM unnest($4::uuid[], $5::text[]) AS r(id,state) CROSS JOIN owned
        WHERE e.origin = $1 AND e.event_id = r.id AND e.published_at IS NULL AND NOT e.quarantined
          AND r.state IN ('ok','retry','invalid')
        RETURNING e.event_id
        """;
}
