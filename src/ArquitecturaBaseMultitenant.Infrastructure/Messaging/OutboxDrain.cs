using ArquitecturaBaseMultitenant.Application.Configuration.Background;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Messaging;

/// <summary>
/// Drena <c>OutboxMessages</c> despertado por <c>DrainOutbox</c> o por la red de seguridad (ADR 0076, KAN-401, KAN-422 y KAN-472).
/// Usa una compuerta única por réplica (<see cref="DrainGate"/>) con corte a los 30 s, espera interna cuando el próximo
/// vencimiento cae en 10 s o menos (que corta una señal nueva) y agendado deduplicado por réplica cuando cae más lejos o cuando
/// todavía falta el anillo de claves.
/// </summary>
internal sealed class OutboxDrain(
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    IOptions<OutboxOptions> options,
    IEnumerable<IKeyRingReadiness> keyRings,
    IOptions<QueueOptions>? queueOptions = null) : IOutboxDrain
{
    internal const int MaxBatchesPerPass = 100;
    internal static readonly TimeSpan ShortWaitThreshold = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MinWakeupDelay = TimeSpan.FromMilliseconds(250);

    private readonly QueueOptions _queueOptions = queueOptions?.Value ?? new QueueOptions();
    private readonly DrainGate _gate = new();
    private readonly Lock _scheduleLock = new();
    private DateTime? _scheduledDueAtUtc;

    public Task DrainBackgroundAsync(CancellationToken cancellationToken) =>
        options.Value.DrainInBackground ? DrainAsync(cancellationToken) : Task.CompletedTask;

    public Task DrainAsync(CancellationToken cancellationToken) =>
        DrainWithCutoffAsync(cutoff: null, cancellationToken);

    internal async Task DrainWithCutoffAsync(TimeSpan? cutoff, CancellationToken cancellationToken)
    {
        var outcome = await _gate.RunAsync(clock, RunPassAsync, cancellationToken, cutoff);
        if (outcome == DrainGateOutcome.CutOff)
        {
            await EnqueueSignalAsync(delay: null, cancellationToken);
        }
    }

    public async Task<int> ProcessOnceAsync(IReadOnlyCollection<IChannelSender> senders, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(senders);
        if (senders.Count == 0)
        {
            return 0;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var processor = scope.ServiceProvider.GetRequiredService<OutboxDeliveryProcessor>();
        return await processor.ProcessOnceAsync(senders, cancellationToken);
    }

    private async Task<bool> RunPassAsync(Func<bool> shouldCutOff, CancellationToken ct)
    {
        var entryUtc = clock.GetUtcNow().UtcDateTime;
        ClearElapsedSchedule(entryUtc);
        if (!await keyRings.AllMatchAsync(ct))
        {
            var retryDelay = TimeSpan.FromSeconds(_queueOptions.KeyRingRetrySeconds);
            await ScheduleEarlierSignalAsync(entryUtc + retryDelay, entryUtc, retryDelay, ct);
            return false;
        }

        while (!ct.IsCancellationRequested)
        {
            var passStartedUtc = clock.GetUtcNow().UtcDateTime;
            ClearElapsedSchedule(passStartedUtc);

            var (channels, leftMoreDue) = await DrainDueBatchesAsync(shouldCutOff, ct);
            if (leftMoreDue)
            {
                return true;
            }

            // Una página completa conciliada pidió otra vuelta al confirmar. Las reservas de la
            // siguiente página aún no se intentaron y no son evidencia de un bloqueo.
            if (channels.Length == 0 || _gate.AnotherPassRequested)
            {
                return false;
            }

            var nextDueUtc = await FindNextDueAsync(channels, passStartedUtc, ct);
            if (nextDueUtc is not { } dueUtc)
            {
                return false;
            }

            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var remaining = dueUtc - nowUtc;
            if (remaining <= ShortWaitThreshold)
            {
                if (shouldCutOff())
                {
                    return true;
                }

                // Una señal nueva (un código que alguien acaba de pedir) corta la espera: el pase termina y la compuerta corre otro
                // con lo nuevo, en vez de dejarlo detrás de un reintento que vence en unos segundos.
                var wait = remaining < MinWakeupDelay ? MinWakeupDelay : remaining;
                if (await _gate.WaitAsync(wait, clock, ct))
                {
                    return false;
                }

                continue;
            }

            await ScheduleEarlierSignalAsync(dueUtc, nowUtc, remaining, ct);
            return false;
        }

        return false;
    }

    private async Task<(string[] Channels, bool LeftMoreDue)> DrainDueBatchesAsync(Func<bool> shouldCutOff, CancellationToken ct)
    {
        var maxPerBatch = options.Value.BatchSize;
        string[] observedChannels = [];

        for (var batchIndex = 0; batchIndex < MaxBatchesPerPass && !ct.IsCancellationRequested; batchIndex++)
        {
            if (batchIndex > 0 && shouldCutOff())
            {
                return (observedChannels, true);
            }

            var (batchChannels, count, cutOffInBatch) = await RunSingleBatchAsync(maxPerBatch, shouldCutOff, ct);
            observedChannels = batchChannels;
            if (observedChannels.Length == 0)
            {
                return ([], false);
            }

            if (cutOffInBatch)
            {
                return (observedChannels, true);
            }

            if (count < maxPerBatch)
            {
                return (observedChannels, false);
            }
        }

        return (observedChannels, !ct.IsCancellationRequested);
    }

    private async Task<(string[] Channels, int Delivered, bool CutOff)> RunSingleBatchAsync(
        int maxItems,
        Func<bool> shouldCutOff,
        CancellationToken ct)
    {
        await using var batchScope = scopeFactory.CreateAsyncScope();
        var channelSenders = batchScope.ServiceProvider.GetServices<IChannelSender>().ToArray();
        if (channelSenders.Length == 0)
        {
            return ([], 0, false);
        }

        var keys = channelSenders.Select(static sender => sender.Key).ToArray();
        var delivery = batchScope.ServiceProvider.GetRequiredService<OutboxDeliveryProcessor>();
        // El reclamo excluye lo vencido. Permití un intento aunque el vencimiento haya agotado el corte.
        var expirationCutOff = await delivery.ExpireDueAsync(keys, shouldCutOff, ct);

        var delivered = 0;

        while (delivered < maxItems && !ct.IsCancellationRequested)
        {
            if (delivered > 0 && (expirationCutOff || shouldCutOff()))
            {
                return (keys, delivered, true);
            }

            if (await delivery.DeliverOneAsync(channelSenders, keys, ct) == 0)
            {
                break;
            }

            delivered++;
        }

        return (keys, delivered, expirationCutOff);
    }

    private async Task<DateTime?> FindNextDueAsync(string[] channels, DateTime afterUtc, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<IOutboxDispatchStore>() is not { } store)
        {
            return null;
        }

        return await store.FindNextDueAtUtcAsync(channels, afterUtc, ct);
    }

    internal void RequestAnotherPass() => _gate.RequestAnotherPass();

    // UnitOfWork ya confirmó el aviso junto con el reintento. Evita agendarlo de nuevo al cerrar este pase.
    // La marca local solo optimiza el pase. No interviene al reservar ni decide si se guarda una señal durable.
    internal void NoteScheduledRetry(DateTime dueUtc)
    {
        // Usar la misma precisión que la fecha que devuelve PostgreSQL.
        dueUtc = StoredInstant.Truncate(dueUtc);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        lock (_scheduleLock)
        {
            if (dueUtc > nowUtc && (_scheduledDueAtUtc is not { } existing || existing <= nowUtc || dueUtc < existing))
                _scheduledDueAtUtc = dueUtc;
        }
    }

    private void ClearElapsedSchedule(DateTime nowUtc)
    {
        lock (_scheduleLock)
        {
            if (_scheduledDueAtUtc is { } scheduled && scheduled <= nowUtc)
            {
                _scheduledDueAtUtc = null;
            }
        }
    }

    private async Task ScheduleEarlierSignalAsync(DateTime dueUtc, DateTime nowUtc, TimeSpan delay, CancellationToken ct)
    {
        DateTime? previous;
        lock (_scheduleLock)
        {
            if (_scheduledDueAtUtc is { } existing && existing > nowUtc && existing <= dueUtc)
            {
                return;
            }

            previous = _scheduledDueAtUtc;
            _scheduledDueAtUtc = dueUtc;
        }

        try
        {
            await EnqueueSignalAsync(delay, ct);
        }
        catch
        {
            lock (_scheduleLock)
            {
                if (_scheduledDueAtUtc == dueUtc)
                {
                    _scheduledDueAtUtc = previous;
                }
            }

            throw;
        }
    }

    private async Task EnqueueSignalAsync(TimeSpan? delay, CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        if (scope.ServiceProvider.GetService<IOutboxDrainService>() is not { } service)
        {
            return;
        }

        await service.EnqueueSignalAsync(delay, ct);
    }
}
