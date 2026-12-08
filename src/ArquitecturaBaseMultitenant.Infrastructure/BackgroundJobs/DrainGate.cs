namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

internal enum DrainGateOutcome
{
    Coalesced = 0,
    Drained = 1,
    CutOff = 2,
}

/// <summary>
/// Compuerta por copia para el drenaje por señal (ADR 0076, KAN-422): a lo sumo un drenaje corre a la vez en la réplica;
/// si llega otra señal mientras drena, deja una marca atómica que el corredor relee antes de salir; y a los 30 s corta
/// para que el llamador reencole otra señal sin acaparar el worker.
/// </summary>
internal sealed class DrainGate
{
    private const int Idle = 0;
    private const int Running = 1;
    private const int RunningWithMore = 2;

    internal static readonly TimeSpan DefaultCutoff = TimeSpan.FromSeconds(30);

    private int _state;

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

    private bool TryEnterOrSignal()
    {
        while (true)
        {
            var current = Volatile.Read(ref _state);
            if (current == Idle)
            {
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
                return false;
            }
        }
    }
}
