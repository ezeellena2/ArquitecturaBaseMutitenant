using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// Inventario del outbox de transporte de la base de prueba. Los escenarios manuales deshabilitan el
/// consumidor de la familia. Publicar la referencia en RabbitMQ no significa haber aplicado el efecto.
/// </summary>
internal static class DispatchTestEvents
{
    internal sealed record Pending(Guid EventId, string Queue, Guid? TenantId, DateTime? DeliveryAt, JsonElement Message, DateTime InsertedAtUtc);

    internal static async Task<List<Pending>> PendingAsync(IServiceProvider services, string contract, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(services.GetRequiredService<IConfiguration>().GetConnectionString("appdb-admin"));
        await db.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            SELECT e.event_id, e.queue, e.tenant_id, e.delivery_at, e.payload, e.inserted_at
            FROM dispatch.dispatch_events e LEFT JOIN dispatch.dispatch_effects f USING (origin,effect_key,revision)
            WHERE e.contract=$1 AND f.status IS DISTINCT FROM 'done'
            """, db);
        command.Parameters.AddWithValue(contract);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<Pending>();
        while (await reader.ReadAsync(ct))
        {
            var message = JsonSerializer.Deserialize<JsonElement>(reader.GetFieldValue<byte[]>(4));
            Guid? tenant = reader.IsDBNull(2) ? null : reader.GetGuid(2);
            Assert.Equal(tenant, message.GetProperty("TenantId").Deserialize<Guid?>());
            rows.Add(new Pending(reader.GetGuid(0), reader.GetString(1), tenant, reader.IsDBNull(3) ? null : reader.GetDateTime(3),
                message, reader.GetDateTime(5)));
        }
        return rows;
    }

    // Simula la recepción para una entrega a mano o un aviso perdido. Una referencia ya publicada
    // queda inocua al arrancar otra réplica, sin borrar el evento ni modificar las filas de negocio.
    internal static async Task TakeAsync(IServiceProvider services, string contract, Guid eventId, CancellationToken ct)
    {
        await using var db = new NpgsqlConnection(services.GetRequiredService<IConfiguration>().GetConnectionString("appdb-admin"));
        await db.OpenAsync(ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO dispatch.dispatch_effects (origin,effect_key,revision,tenant_id,status,resolved_at)
            SELECT origin,effect_key,revision,tenant_id,'done',clock_timestamp()
            FROM dispatch.dispatch_events WHERE event_id=$1 AND contract=$2
            """, db);
        command.Parameters.AddWithValue(eventId);
        command.Parameters.AddWithValue(contract);
        Assert.Equal(1, await command.ExecuteNonQueryAsync(ct));
    }
}
