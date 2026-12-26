using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>Los avisos con fecha que quedaron guardados para la cola, leídos de su tabla.</summary>
internal static class ScheduledNotices
{
    internal static async Task<IReadOnlyList<(TMessage Message, DateTime DeliverAtUtc)>> ListAsync<TMessage>(ApiFactory factory, string contract,
        Func<TMessage, bool> belongs, CancellationToken ct) where TMessage : class, IQueuedMessage
    {
        await using var db = NpgsqlDataSource.Create(factory.AdminConnectionString);
        await using var command = db.CreateCommand("""
            SELECT payload, coalesce(delivery_at, inserted_at) FROM dispatch.dispatch_events WHERE contract = $1 ORDER BY coalesce(delivery_at, inserted_at)
            """);
        command.Parameters.AddWithValue(contract);
        var found = new List<(TMessage, DateTime)>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var message = JsonSerializer.Deserialize<TMessage>(reader.GetFieldValue<byte[]>(0))!;
            if (belongs(message)) found.Add((message, reader.GetDateTime(1)));
        }

        return found;
    }
}
