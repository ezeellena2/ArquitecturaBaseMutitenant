using Microsoft.Extensions.Diagnostics.HealthChecks;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Estado de las conexiones de esta copia. Sin conexiones ni consultas desde /health.</summary>
internal sealed class RabbitMqHealthCheck : IHealthCheck
{
    private int _expected;
    private int _active;
    private IChannel? _publisher;

    internal void Expect(int subscriptions) => Volatile.Write(ref _expected, subscriptions);
    internal void Subscribed() => Interlocked.Increment(ref _active);
    internal void Disconnected() => Interlocked.Decrement(ref _active);
    internal void ObservePublisher(IChannel? channel) => Volatile.Write(ref _publisher, channel);

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var expected = Volatile.Read(ref _expected);
        // Una copia que solo publica conecta bajo demanda. Hasta entonces no hay evidencia de conexión.
        var connected = expected > 0 ? Volatile.Read(ref _active) == expected : Volatile.Read(ref _publisher)?.IsOpen == true;
        return Task.FromResult(connected
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("RabbitMQ connection is not ready."));
    }
}
