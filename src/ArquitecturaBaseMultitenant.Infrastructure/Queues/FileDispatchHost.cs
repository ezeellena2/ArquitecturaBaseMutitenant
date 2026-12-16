using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Infrastructure.Queues;

/// <summary>Suscripción de archivos y publicador del origen. La ruta de altas se decide en PostgreSQL.</summary>
internal sealed partial class FileDispatchHost(
    IConfiguration configuration, IHostEnvironment environment, IHostApplicationLifetime lifetime,
    DatabaseConnections database, QueuedMessageCatalog catalog, QueuedMessageRunner runner,
    IOptions<QueueOptions> options, TimeProvider clock, DispatchMetrics metrics,
    ILogger<FileDispatchHost> logger) : IHostedService, IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private Task _running = Task.CompletedTask;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = FileDispatchSettings.Read(configuration, database);
        if (environment.IsDevelopment())
            await FileDispatchDevelopment.PrepareAsync(settings, configuration, cancellationToken);

        await settings.VerifyOriginAsync(cancellationToken);
        _running = RunAsync(settings);
    }

    private async Task RunAsync(FileDispatchSettings settings)
    {
        var token = _stop.Token;
        await using var source = NpgsqlDataSource.Create(DatabaseConnections.FileReceiver(settings.Receiver));
        var receiver = new DispatchReceiver(source, new DispatchMessageReader(catalog), runner, clock, options);
        var consumer = new DispatchSubscription(settings.Broker, metrics, clock);
        var publisher = new DispatchPublisher(settings.Publisher, settings.Origin, settings.Broker, clock, metrics);
        var publish = publisher.RunAsync(token);
        var receive = consumer.RunAsync(settings.Origin, "files", 2, receiver.ReceiveAsync, token);
        // Un fallo definitivo de una mitad no puede quedar oculto por la espera indefinida de la otra.
        await Task.WhenAny(publish, receive);
        if (!token.IsCancellationRequested)
        {
            TransportStopped(logger);
            lifetime.StopApplication();
            await _stop.CancelAsync();
        }
        try { await Task.WhenAll(publish, receive); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) { TransportStopped(logger); }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stop.CancelAsync();
        await _running.WaitAsync(cancellationToken);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _stop.Dispose();
    }

    [LoggerMessage(Level = LogLevel.Critical, Message = "File dispatch stopped unexpectedly. Stopping host.")]
    private static partial void TransportStopped(ILogger logger);
}
