namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

internal enum DrainGateOutcome
{
    Coalesced = 0,
    Drained = 1,
    CutOff = 2,
}

/// <summary>
/// Compuerta por copia para el drenaje por señal (ADR 0076, KAN-422): a lo sumo un drenaje corre a la vez en la réplica;
/// si llega otra señal mientras drena, deja una marca atómica que el corredor relee antes de salir y despierta la espera corta
/// del pase en curso (<see cref="WaitAsync"/>), para que lo nuevo no espere detrás de un reintento; y a los 30 s corta para que
/// el llamador reencole otra señal sin acaparar el worker.
/// </summary>
internal sealed class DrainGate
{
    private const int Idle = 0;
    private const int Running = 1;
    private const int RunningWithMore = 2;

    internal static readonly TimeSpan DefaultCutoff = TimeSpan.FromSeconds(30);

    internal bool AnotherPassRequested => Volatile.Read(ref _state) == RunningWithMore;

    private int _state;
    private TaskCompletionSource _moreArrived = NewSignal();

    internal async Task<DrainGateOutcome> RunAsync(
        TimeProvider clock,
        Func<Func<bool>, CancellationToken, Task<bool>> drainPassAsync,
        CancellationToken ct,
        TimeSpan? cutoff = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(drainPassAsync);

        if (!TryEnterOrSignal())
        {
            return DrainGateOutcome.Coalesced;
        }

        var window = cutoff ?? DefaultCutoff;
        var deadlineUtc = clock.GetUtcNow().UtcDateTime + window;
        bool ShouldCutOff() => clock.GetUtcNow().UtcDateTime >= deadlineUtc;

        var released = false;
        try
        {
            while (true)
            {
                // Primero la espera nueva y después se borra la marca: una señal que llega en el medio despierta la espera nueva.
                Volatile.Write(ref _moreArrived, NewSignal());
                Interlocked.CompareExchange(ref _state, Running, RunningWithMore);

                var leftMoreDue = await drainPassAsync(ShouldCutOff, ct);
                if (leftMoreDue)
                {
                    Interlocked.Exchange(ref _state, Idle);
                    released = true;
                    return DrainGateOutcome.CutOff;
                }

                if (Interlocked.CompareExchange(ref _state, Idle, Running) == Running)
                {
                    released = true;
                    return DrainGateOutcome.Drained;
                }

                if (ShouldCutOff())
                {
                    Interlocked.Exchange(ref _state, Idle);
                    released = true;
                    return DrainGateOutcome.CutOff;
                }
            }
        }
        finally
        {
            if (!released)
            {
                Interlocked.Exchange(ref _state, Idle);
            }
        }
    }

    /// <summary>
    /// Espera <paramref name="delay"/> dentro de un pase, o menos si llega otra señal mientras tanto. Devuelve <c>true</c> si la
    /// cortó una señal: el pase termina y la compuerta corre otro enseguida, con lo nuevo.
    /// </summary>
    internal async Task<bool> WaitAsync(TimeSpan delay, TimeProvider clock, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var moreArrived = Volatile.Read(ref _moreArrived).Task;
        if (moreArrived.IsCompleted)
        {
            return KeepRunning();
        }

        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var elapsed = Task.Delay(delay, clock, waiting.Token);
        if (await Task.WhenAny(elapsed, moreArrived) == moreArrived)
        {
            await waiting.CancelAsync();
            return KeepRunning();
        }

        await elapsed;
        return false;
    }

    /// <summary>Despertado por una señal, el pase termina: la marca asegura que la compuerta corra otro antes de soltarse.</summary>
    private bool KeepRunning()
    {
        Interlocked.CompareExchange(ref _state, RunningWithMore, Running);
        return true;
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    // Una página llena puede pedir otra vuelta al drenaje activo, sin tomar la compuerta si está libre.
    internal void RequestAnotherPass() => TryEnterOrSignal(signalOnly: true);

    private bool TryEnterOrSignal(bool signalOnly = false)
    {
        while (true)
        {
            var current = Volatile.Read(ref _state);
            if (current == Idle)
            {
                if (signalOnly) return false;
                if (Interlocked.CompareExchange(ref _state, Running, Idle) == Idle)
                {
                    return true;
                }

                continue;
            }

            if (current == RunningWithMore)
            {
                return false;
            }

            if (Interlocked.CompareExchange(ref _state, RunningWithMore, Running) == Running)
            {
                Volatile.Read(ref _moreArrived).TrySetResult();
                return false;
            }
        }
    }
}
