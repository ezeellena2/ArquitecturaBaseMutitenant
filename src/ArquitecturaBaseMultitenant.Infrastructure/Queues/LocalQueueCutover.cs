using ArquitecturaBaseMultitenant.Application.Models.Files;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Decisión de arranque por copia. El corte exige verificar todas las familias instaladas.</summary>
internal sealed class LocalQueueCutover(QueuedMessageCatalog catalog)
{
    private static readonly string[] Candidates =
    [
        "files", "work", "outbox", "whatsapp", "assistant", "forms", "formpublications",
        "whatsappassistant", "whatsappinbound", "whatsapptranscription", "helpdesk"
    ];

    internal IReadOnlySet<string> ActiveFamilies { get; private set; } = new HashSet<string>();

    // La misma sesión del publicador, incluso en la réplica suplente. Al cerrarse libera los
    // bloqueos. Si se revirtió mientras estaba desconectada, hace falta revisar las rutas antes de reiniciar.
    internal async Task ProtectAsync(NpgsqlConnection db, CancellationToken ct)
    {
        if (ActiveFamilies.Count == 0) throw new InvalidOperationException("Missing verified RabbitMQ routes.");
        var families = ActiveFamilies.ToArray();
        await using var guard = new NpgsqlCommand("""
            SELECT pg_advisory_lock_shared(hashtextextended('dispatch:local:retired:' || family,0))
            FROM unnest($1::text[]) AS f(family)
            """, db);
        guard.Parameters.AddWithValue(families);
        await guard.ExecuteNonQueryAsync(ct);

        // Leer después del bloqueo para ver también un cambio de ruta que haya terminado durante la espera.
        await using var verify = new NpgsqlCommand("""
            SELECT count(*) FROM dispatch.routes WHERE family=ANY($1) AND origin='local' AND rabbit
            """, db);
        verify.Parameters.AddWithValue(families);
        if (await verify.ExecuteScalarAsync(ct) is not long count || count != families.Length)
            throw new InvalidOperationException("RabbitMQ routes changed. Check the active routes before restarting.");
    }

    internal async Task InspectAsync(NpgsqlConnection db, CancellationToken ct)
    {
        // Solo identificadores de la lista cerrada. Una sola instantánea para que un sobre que pasa
        // de la bandeja de salida a la cola física nunca quede entre dos lecturas.
        ActiveFamilies = new HashSet<string>();
        var installed = Candidates.Intersect(catalog.All.Select(x => x.Queue), StringComparer.Ordinal).ToArray();
        if (installed.Length == 0) throw new InvalidOperationException("No supported RabbitMQ routes installed.");
        // El retiro local es opcional y atómico. Si queda alguna tabla, exigir el inventario
        // de pendientes de las familias instaladas antes de habilitar sus rutas.
        await using var inventory = new NpgsqlCommand("""
            SELECT EXISTS (SELECT FROM pg_catalog.pg_tables
                WHERE schemaname='messaging' AND starts_with(tablename,'wolverine_'))
            """, db);
        var historical = await inventory.ExecuteScalarAsync(ct) is true;
        // Soporte nació con el transporte actual. Nunca tuvo una tabla histórica de Wolverine.
        var empty = string.Join(" UNION ALL ", installed.Select(name => historical && name != "helpdesk" ? $"""
            SELECT '{name}' AS family
            WHERE NOT EXISTS (SELECT FROM messaging.wolverine_queue_{name})
              AND NOT EXISTS (SELECT FROM messaging.wolverine_queue_{name}_scheduled)
            """ : $"SELECT '{name}' AS family"));
        var pending = historical ? """
            SELECT message_type FROM messaging.wolverine_incoming_envelopes WHERE status <> 'Handled'
            UNION ALL SELECT message_type FROM messaging.wolverine_outgoing_envelopes
            UNION ALL SELECT message_type FROM messaging.wolverine_dead_letters WHERE archived_at IS NULL OR replayable
            """ : "SELECT NULL::text AS message_type WHERE false";
        // El rescate incrementa CleanupAttempts antes de llamar a route_files. Incluso una baja
        // con cero intentos y sin sobre puede producir un envío histórico cuando venza su espera.
        // file_history incluye tanto encargos individuales como miembros de lotes.
        await using var check = new NpgsqlCommand($"""
            WITH pending AS ({pending}), blocked AS (
                SELECT DISTINCT c.family FROM pending p
                LEFT JOIN unnest($1::text[], $2::text[]) c(identity_name, family) ON c.identity_name=p.message_type
            ), released AS (
                SELECT "Id" AS id, "TenantId" AS tenant_id FROM tenant."StoredFiles"
                WHERE "ReleasedAtUtc" IS NOT NULL AND "CleanupAttempts" < {StoredFileCleanupPolicy.MaxRescueAttempts}
                UNION ALL
                SELECT "Id", NULL::uuid FROM platform."PlatformStoredFiles"
                WHERE "ReleasedAtUtc" IS NOT NULL AND "CleanupAttempts" < {StoredFileCleanupPolicy.MaxRescueAttempts}
            )
            SELECT r.family FROM dispatch.routes r JOIN ({empty}) ready USING (family)
            WHERE r.origin='local' AND r.rabbit
              AND NOT EXISTS (SELECT FROM blocked b WHERE b.family IS NULL OR b.family=r.family)
              AND (r.family <> 'files' OR NOT EXISTS (
                  SELECT FROM released f WHERE NOT EXISTS (
                      SELECT FROM dispatch.file_history h
                      WHERE h.origin=r.origin AND h.file_id=f.id AND h.tenant_id IS NOT DISTINCT FROM f.tenant_id
                        AND h.contract='files.delete-stored-files'
                  )
              ))
            """, db);
        check.Parameters.AddWithValue(catalog.All.Select(x => x.Identity).ToArray());
        check.Parameters.AddWithValue(catalog.All.Select(x => x.Queue).ToArray());
        await using var reader = await check.ExecuteReaderAsync(ct);
        var ready = new HashSet<string>(StringComparer.Ordinal);
        while (await reader.ReadAsync(ct))
            ready.Add(reader.GetString(0));
        // Dentro de la transacción que activa las rutas. No confirmar el corte si se necesita
        // algún consumidor anterior. La versión de drenaje conserva el historial.
        var required = catalog.All.Select(x => x.Queue).Except(ready, StringComparer.Ordinal).Order().ToArray();
        if (required.Length != 0)
            throw new InvalidOperationException(
                $"Legacy work or inactive RabbitMQ routes in {string.Join(", ", required)}. Check routes and drain historical work with version 73e27ddeb.");
        ActiveFamilies = ready;
    }
}
