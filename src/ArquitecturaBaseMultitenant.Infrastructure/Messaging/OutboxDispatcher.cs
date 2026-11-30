using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using Microsoft.Extensions.DependencyInjection;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>Busca periódicamente avisos pendientes y entrega cada uno mediante el servicio de Application. Cada aviso tiene su propio scope y commit para aislar reintentos.</summary>
internal sealed class OutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<OutboxOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    ILogger<OutboxDispatcher> logger) : PeriodicWorker(TimeSpan.FromSeconds(options.Value.PollIntervalSeconds), timeProvider, logger)
{
    internal const int MaxBatchesPerIteration = 100;
    private static readonly TimeSpan MinWakeupDelay = TimeSpan.FromMilliseconds(250);
    private string[] _channels = [];
    private bool _keyRingsReady;
    private bool _queueLeftDue;
    private DateTime _drainStartedUtc;

    protected override async Task RunIterationAsync(CancellationToken ct)
    {
        // 0064 §11: una copia con otro anillo no abre lo que guardaron las demás ni escribe lo que ellas no podrían abrir.
        _keyRingsReady = false;
        foreach (var keyRing in keyRings) if (!await keyRing.MatchesAsync(ct)) return;
        _keyRingsReady = true;
        _queueLeftDue = false;
        // Lo que vence desde acá puede no haber estado listo cuando la vuelta lo buscó: el despertador lo cuenta.
        _drainStartedUtc = Clock.GetUtcNow().UtcDateTime;
        var batchSize = options.Value.BatchSize;
        // Si un lote salió lleno, seguimos drenando enseguida sin dormir PollIntervalSeconds; cada lote renueva el scope del transporte.
        var batch = 0;
        for (; batch < MaxBatchesPerIteration && !ct.IsCancellationRequested; batch++)
        {
            await using var senderScope = scopeFactory.CreateAsyncScope();
            var senders = senderScope.ServiceProvider.GetServices<IChannelSender>().ToArray();
            _channels = [.. senders.Select(sender => sender.Key)];
            if (senders.Length == 0) return;
            var processor = senderScope.ServiceProvider.GetRequiredService<OutboxDeliveryProcessor>();
            var processed = 0;
            for (; processed < batchSize && !ct.IsCancellationRequested; processed++)
                if (await processor.ProcessOnceAsync(senders, ct) == 0) break;
            if (processed < batchSize) break;
        }
        // La vuelta cortó con todos los lotes llenos: lo vencido que quedó no tiene fecha futura que lo despierte.
        _queueLeftDue = batch == MaxBatchesPerIteration;
    }

    protected override async ValueTask<bool> WaitForNextIterationAsync(PeriodicTimer timer, CancellationToken ct)
    {
        if (!_keyRingsReady || _channels.Length == 0) return await base.WaitForNextIterationAsync(timer, ct);
        if (_queueLeftDue)
        {
            await Task.Delay(MinWakeupDelay, Clock, ct);
            return true;
        }
        await using var scope = scopeFactory.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<IOutboxDispatchStore>() is not { } store)
            return await base.WaitForNextIterationAsync(timer, ct);
        if (await store.FindNextDueAtUtcAsync(_channels, _drainStartedUtc, ct) is not { } nextDueAtUtc)
            return await base.WaitForNextIterationAsync(timer, ct);
        var interval = TimeSpan.FromSeconds(options.Value.PollIntervalSeconds);
        var remaining = nextDueAtUtc - Clock.GetUtcNow().UtcDateTime;
        if (remaining >= interval) return await base.WaitForNextIterationAsync(timer, ct);
        var delay = remaining < MinWakeupDelay ? MinWakeupDelay : remaining;
        await Task.Delay(delay, Clock, ct);
        return true;
    }
}
