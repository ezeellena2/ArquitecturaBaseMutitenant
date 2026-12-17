using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>
/// Dice si una cola de Wolverine tiene sobres esperando consumidor (<c>messaging.wolverine_queue_&lt;cola&gt;</c>). La red de
/// seguridad lo pregunta antes de reencolar en una cola dedicada: con sobres esperando, lo que rescataría ya está en la fila o
/// llega detrás de ella, y reencolarlo solo suma duplicados; con el consumidor apagado en todas las copias, la fila crecería sin
/// límite y después demoraría lo nuevo.
/// </summary>
internal sealed class QueuedMessageBacklog(DatabaseConnections connections, LocalQueueCutover? cutover = null)
{
    public async Task<bool> HasWaitingAsync(string queue, CancellationToken ct)
    {
        if (cutover?.Retired.Contains(queue) == true) return false;
        await using var connection = new NpgsqlConnection(connections.Messaging);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(WaitingSql(queue), connection);
        return await command.ExecuteScalarAsync(ct) is true;
    }

    /// <summary>El nombre de la cola pasó por <see cref="QueuedMessageDefinition.IsValidQueueName"/>: solo minúsculas, dígitos y guiones.</summary>
    internal static string WaitingSql(string queue)
    {
        if (!QueuedMessageDefinition.IsValidQueueName(queue))
        {
            throw new ArgumentException($"'{queue}' is not a valid queue name.", nameof(queue));
        }

        // Wolverine traduce los guiones del nombre lógico a guiones bajos en PostgreSQL.
        var physicalQueue = queue.Replace('-', '_');
        return $"SELECT EXISTS (SELECT 1 FROM \"{QueuesRegistration.SchemaName}\".\"wolverine_queue_{physicalQueue}\")";
    }
}
