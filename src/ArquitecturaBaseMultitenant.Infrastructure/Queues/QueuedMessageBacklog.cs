using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Solo ante ítems rescatables, evita duplicar señales si la cola dedicada ya tiene entregas listas.
/// El rol de recepción está limitado al origen de esta base. Una copia productora sin ese rol
/// puede volver a emitir el aviso y el consumidor conserva el reclamo individual del efecto.
/// </summary>
internal sealed class QueuedMessageBacklog(IConfiguration configuration, DatabaseConnections connections)
{
    public async Task<bool> HasWaitingAsync(string queue, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("file-receiver"))) return false;

        var settings = FileDispatchSettings.Read(configuration, connections);
        await using var db = DatabaseConnections.ForRoleValidation(settings.Receiver);
        await db.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT EXISTS (
                SELECT FROM dispatch.dispatch_events e
                LEFT JOIN dispatch.dispatch_effects f USING (origin,effect_key,revision)
                WHERE e.origin=$1 AND e.queue=$2 AND NOT e.quarantined
                  AND (e.delivery_at IS NULL OR e.delivery_at<=statement_timestamp())
                  AND (e.retry_at IS NULL OR e.retry_at<=statement_timestamp())
                  AND (f.status IS NULL
                    OR (f.status='ready' AND (f.not_before IS NULL OR f.not_before<=statement_timestamp()))
                    OR (f.status='sending' AND f.lease_expires_at>statement_timestamp())))
            """, db);
        command.Parameters.AddWithValue(settings.Origin);
        command.Parameters.AddWithValue(queue);
        return await command.ExecuteScalarAsync(ct) is true;
    }
}
