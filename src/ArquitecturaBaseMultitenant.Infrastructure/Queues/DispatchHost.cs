using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Recuperación al arrancar, sin calendario.</summary>
internal interface ILocalDispatchRecovery
{
    Task RecoverAsync(CancellationToken ct);
}

/// <summary>Un publicador por origen. Cada copia escucha solo las colas que puede consumir.</summary>
internal sealed partial class DispatchHost(
    IConfiguration configuration, IHostEnvironment environment, IHostApplicationLifetime lifetime,
    DatabaseConnections database, QueuedMessageCatalog catalog, QueuedMessageRunner runner,
    IOptions<QueueOptions> options, TimeProvider clock, DispatchMetrics metrics,
    IServiceProvider services, ILogger<DispatchHost> logger) : IHostedService, IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    // El host se libera solo si el transporte se cae, y quien lo aloja puede volver a detenerlo.
    private readonly Lock _gate = new();
    private bool _disposed;
    private Task _running = Task.CompletedTask;

    internal static Task PrepareLocalAsync(IServiceProvider provider, LocalQueueCutover cutover, CancellationToken ct)
    {
        var config = provider.GetRequiredService<IConfiguration>();
        var settings = RabbitMqDispatchSettings.Read(config, provider.GetRequiredService<DatabaseConnections>());
        return PrepareAsync(settings, config, LocalQueues(provider.GetRequiredService<QueuedMessageCatalog>()), cutover, ct);
    }

    private static IEnumerable<string> LocalQueues(QueuedMessageCatalog messages) =>
        messages.Listeners.Select(entry => entry.QueueName).Append(QueuesRegistration.WorkQueueName);

    private static Task PrepareAsync(RabbitMqDispatchSettings settings, IConfiguration config, IEnumerable<string> queues,
        LocalQueueCutover? cutover, CancellationToken ct) =>
        DispatchDevelopment.PrepareAsync(settings, config, queues, cutover, ct);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = RabbitMqDispatchSettings.Read(configuration, database);
        var subscriptions = Subscriptions();
        var local = configuration.GetValue<bool>("FileDispatch:LocalCutover");
        if (!local)
        {
            if (environment.IsDevelopment())
                await PrepareAsync(settings, configuration, subscriptions.Keys, null, cancellationToken);
            await settings.VerifyOriginAsync(cancellationToken);
        }

        // Una copia de drenaje puede consumir eventos históricos aunque ya no estén activas
        // todas las rutas. Solo se recupera si los productores pueden encolar cada relevo.
        if (local || (!environment.IsEnvironment("Testing") && await settings.HasActiveRoutesAsync(LocalQueues(catalog), cancellationToken)))
        {
            await using var scope = services.CreateAsyncScope();
            await DispatchDevelopment.RecoverAsync(settings.Publisher,
                scope.ServiceProvider.GetServices<ILocalDispatchRecovery>(), cancellationToken);
        }
        _running = RunAsync(settings, subscriptions);
    }

    private Dictionary<string, ushort> Subscriptions()
    {
        var queues = new Dictionary<string, ushort>(StringComparer.Ordinal) { ["files"] = 2 };
        var additional = configuration["FileDispatch:AdditionalQueues"] ?? string.Empty;
        var names = configuration.GetValue<bool>("FileDispatch:LocalCutover")
            ? LocalQueues(catalog)
            : additional.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var name in names)
        {
            if (name == QueuesRegistration.WorkQueueName)
            {
                queues[name] = checked((ushort)options.Value.WorkParallelMessages);
                continue;
            }
            var listener = catalog.Listeners.SingleOrDefault(entry => entry.QueueName == name)
                ?? throw new InvalidOperationException("Queue not registered on this host.");
            queues[name] = listener.IsEnabled?.Invoke(services) == false ? (ushort)0 : checked((ushort)listener.MaxParallelMessages);
        }
        if (!options.Value.FileWorkerEnabled) queues["files"] = 0;
        return queues;
    }

    private async Task RunAsync(RabbitMqDispatchSettings settings, IReadOnlyDictionary<string, ushort> subscriptions)
    {
        var token = _stop.Token;
        await using var source = NpgsqlDataSource.Create(DatabaseConnections.DispatchReceiver(settings.Receiver));
        var receiver = new DispatchReceiver(source, new DispatchMessageReader(catalog), runner, clock, options);
        var health = services.GetRequiredService<RabbitMqHealthCheck>();
        health.Expect(subscriptions.Values.Count(value => value > 0));
        var consumer = new DispatchSubscription(settings.Broker, metrics, clock, runner.SharedSubscriptions(catalog),
            environment.IsDevelopment() || environment.IsEnvironment("Testing"), health,
            services.GetService<BackgroundWakeupBootstrap>() is { } wakeup ? wakeup.RecoverAfterReconnection : null);
        var publisher = new DispatchPublisher(settings.Publisher, settings.Origin, settings.Broker, clock, metrics,
            services.GetService<LocalQueueCutover>(), health);
        var tasks = new List<Task> { publisher.RunAsync(token) };
        foreach (var (queue, concurrency) in subscriptions)
            if (concurrency > 0)
                tasks.Add(consumer.RunAsync(settings.Origin, queue, concurrency, receiver.ReceiveAsync, token));
        await Task.WhenAny(tasks);
        if (!token.IsCancellationRequested)
        {
            TransportStopped(logger);
            lifetime.StopApplication();
            Cancel();
        }
        try { await Task.WhenAll(tasks); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) { TransportStopped(logger); }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        Cancel();
        await _running.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _stop.Cancel();
            _stop.Dispose();
        }
    }

    private void Cancel()
    {
        lock (_gate)
        {
            if (!_disposed) _stop.Cancel();
        }
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "Message dispatch stopped unexpectedly. Stopping host.")]
    private static partial void TransportStopped(ILogger logger);
}
