using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Solo el puntero al registro viaja por RabbitMQ. La base conserva el contenido y el ámbito.</summary>
internal readonly record struct DispatchWire(Guid Id, Guid Lineage, string Contract, string Queue)
{
    internal bool Dedicated { get; init; }
    internal string Route => Dedicated ? WorkRoute(Contract) : "dispatch." + Queue;
    internal static string WorkRoute(string contract) => "dispatch.work." + contract;

    // Las entregas diferidas mediante x-opt-delivery-time requieren RabbitMQ 4.4.
    internal static void CheckBroker(IConnection connection)
    {
        if (connection.ServerProperties?.TryGetValue("version", out var value) != true
            || value is not byte[] bytes || !SupportsDeliveryTime(System.Text.Encoding.ASCII.GetString(bytes)))
            throw new IOException("Delayed delivery requires RabbitMQ 4.4 or later.");
    }

    internal static bool SupportsDeliveryTime(string version) =>
        Version.TryParse(version.Split('-', '+')[0], out var parsed) && parsed >= new Version(4, 4);

    internal bool IsValid => Id != Guid.Empty && Lineage != Guid.Empty && Contract is { Length: <= 255 } &&
        QueuedMessageDefinition.IsValidIdentity(Contract) && QueuedMessageDefinition.IsValidQueueName(Queue);

    internal static bool TryRead(string queue, BasicDeliverEventArgs delivery, out DispatchWire pointer,
        IReadOnlyDictionary<string, bool>? subscriptions = null)
    {
        pointer = default;
        var props = delivery.BasicProperties;
        if (delivery.Body.Length != 16 || delivery.Exchange.Length != 0 ||
            !Guid.TryParseExact(props.MessageId, "D", out var eventId) ||
            eventId != new Guid(delivery.Body.Span) ||
            props.Headers?.TryGetValue("lineage", out var value) != true ||
            value is not byte[] { Length: 36 } bytes || !Guid.TryParseExact(System.Text.Encoding.ASCII.GetString(bytes), "D", out var lineage))
            return false;

        pointer = new DispatchWire(eventId, lineage, props.Type ?? string.Empty, queue);
        if (queue == QueuesRegistration.WorkQueueName && delivery.RoutingKey != pointer.Route
            && subscriptions?.GetValueOrDefault(pointer.Contract) == true)
            pointer = pointer with { Dedicated = true };
        return pointer.IsValid && delivery.RoutingKey == pointer.Route;
    }

    internal async Task PublishAsync(IChannel channel, DateTimeOffset? due, CancellationToken ct)
    {
        var headers = new Dictionary<string, object?> { ["lineage"] = Lineage.ToString("D") };
        if (due.HasValue) headers["x-opt-delivery-time"] = due.Value.ToUnixTimeMilliseconds();
        var props = new BasicProperties
        {
            MessageId = Id.ToString("D"),
            Type = Contract,
            Persistent = true,
            ContentType = "application/octet-stream",
            Headers = headers
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        await channel.BasicPublishAsync(string.Empty, Route, true, props, Id.ToByteArray(), timeout.Token);
    }
}
