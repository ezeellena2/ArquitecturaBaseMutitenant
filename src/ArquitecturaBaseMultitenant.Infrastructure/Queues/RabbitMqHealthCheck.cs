using System.Diagnostics;
using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Estado de las conexiones de esta copia. Ni la consulta de Plataforma ni la de salud abren conexiones.</summary>
internal sealed class RabbitMqHealthCheck : IHealthCheck
{
    private readonly Lock _gate = new();
    private readonly HashSet<string> _expected = new(StringComparer.Ordinal);
    private readonly HashSet<string> _active = new(StringComparer.Ordinal);
    private readonly DateTime _startedAtUtc = StartTimeUtc();
    private IChannel? _publisher;

    internal void Expect(IReadOnlyDictionary<string, ushort> subscriptions)
    {
        lock (_gate)
        {
            _expected.Clear();
            foreach (var (queue, concurrency) in subscriptions)
                if (concurrency > 0) _expected.Add(queue);
        }
    }

    internal void Subscribed(string queue)
    {
        lock (_gate) _active.Add(queue);
    }

    internal void Disconnected(string queue)
    {
        lock (_gate) _active.Remove(queue);
    }

    internal void ObservePublisher(IChannel? channel) => Volatile.Write(ref _publisher, channel);

    internal DispatchHostRow Snapshot(IEnumerable<string> installed)
    {
        var assembly = typeof(DispatchHost).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version!.ToString();
        lock (_gate)
        {
            var queues = installed.Union(_expected, StringComparer.Ordinal).Order(StringComparer.Ordinal)
                .Select(queue => new WorkQueueResponse(queue, _expected.Contains(queue), _active.Contains(queue))).ToArray();
            return new(version, _startedAtUtc, Volatile.Read(ref _publisher)?.IsOpen == true, queues);
        }
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        // Una copia que solo publica conecta bajo demanda. Hasta entonces no hay evidencia de conexión.
        bool connected;
        lock (_gate)
            connected = _expected.Count > 0 ? _expected.SetEquals(_active) : Volatile.Read(ref _publisher)?.IsOpen == true;
        return Task.FromResult(connected
            ? HealthCheckResult.Healthy()
            : HealthCheckResult.Degraded("RabbitMQ connection is not ready."));
    }

    private static DateTime StartTimeUtc()
    {
        using var process = Process.GetCurrentProcess();
        return process.StartTime.ToUniversalTime();
    }
}
