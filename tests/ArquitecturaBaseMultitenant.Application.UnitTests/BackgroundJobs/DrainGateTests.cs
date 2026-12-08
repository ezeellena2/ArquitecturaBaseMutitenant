using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.BackgroundJobs;

public sealed class DrainGateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Concurrent_signal_marks_has_more_and_active_drain_repeats_before_exiting()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 5, 0, 0, TimeSpan.Zero));
        var gate = new DrainGate();
        var enteredFirstPass = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowFirstPassToFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var passes = 0;

        var firstTask = gate.RunAsync(clock, async (_, ct) =>
        {
            var current = Interlocked.Increment(ref passes);
            if (current == 1)
            {
                enteredFirstPass.TrySetResult();
                await allowFirstPassToFinish.Task.WaitAsync(ct);
            }

            return false;
        }, Ct);

        await enteredFirstPass.Task.WaitAsync(TimeSpan.FromSeconds(2), Ct);

        var secondOutcome = await gate.RunAsync(clock, (_, _) => Task.FromResult(false), Ct);
        Assert.Equal(DrainGateOutcome.Coalesced, secondOutcome);

        allowFirstPassToFinish.TrySetResult();
        var firstOutcome = await firstTask;

        Assert.Equal(DrainGateOutcome.Drained, firstOutcome);
        Assert.Equal(2, passes);
    }

    [Fact]
    public async Task Cutoff_at_thirty_seconds_stops_and_releases_gate_for_next_signal()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 5, 0, 0, TimeSpan.Zero));
        var gate = new DrainGate();

        var firstOutcome = await gate.RunAsync(clock, (shouldCutOff, _) =>
        {
            Assert.False(shouldCutOff());
            clock.Advance(TimeSpan.FromSeconds(30));
            Assert.True(shouldCutOff());
            return Task.FromResult(true);
        }, Ct);

        Assert.Equal(DrainGateOutcome.CutOff, firstOutcome);

        var nextOutcome = await gate.RunAsync(clock, (_, _) => Task.FromResult(false), Ct);
        Assert.Equal(DrainGateOutcome.Drained, nextOutcome);
    }

    [Fact]
    public async Task Faulted_pass_releases_gate_so_next_signal_can_drain()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 5, 0, 0, TimeSpan.Zero));
        var gate = new DrainGate();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            gate.RunAsync(clock, (_, _) => throw new InvalidOperationException("Simulated failure."), Ct));

        var recovered = await gate.RunAsync(clock, (_, _) => Task.FromResult(false), Ct);
        Assert.Equal(DrainGateOutcome.Drained, recovered);
    }

    [Fact]
    public async Task Signal_during_short_wait_wakes_the_pass_and_the_gate_drains_again_without_waiting_the_retry()
    {
        // Un reintento vence en 8 s y el pase espera; alguien pide su código: la señal corta la espera y otro pase lo drena ya.
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 5, 0, 0, TimeSpan.Zero));
        var gate = new DrainGate();
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var passes = 0;
        bool? wokenBySignal = null;

        var running = gate.RunAsync(clock, async (_, ct) =>
        {
            if (Interlocked.Increment(ref passes) == 1)
            {
                var wait = gate.WaitAsync(TimeSpan.FromSeconds(8), clock, ct);
                waiting.TrySetResult();
                wokenBySignal = await wait;
            }

            return false;
        }, Ct);

        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(2), Ct);
        Assert.Equal(DrainGateOutcome.Coalesced, await gate.RunAsync(clock, (_, _) => Task.FromResult(false), Ct));

        Assert.Equal(DrainGateOutcome.Drained, await running.WaitAsync(TimeSpan.FromSeconds(2), Ct));
        Assert.True(wokenBySignal);
        Assert.Equal(2, passes);
    }

    [Fact]
    public async Task Short_wait_without_signal_lasts_its_delay()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 5, 0, 0, TimeSpan.Zero));
        var gate = new DrainGate();
        bool? wokenBySignal = null;

        var running = gate.RunAsync(clock, async (_, ct) =>
        {
            wokenBySignal = await gate.WaitAsync(TimeSpan.FromSeconds(8), clock, ct);
            return false;
        }, Ct);

        await Task.Delay(50, Ct);
        Assert.False(running.IsCompleted);
        clock.Advance(TimeSpan.FromSeconds(8));

        Assert.Equal(DrainGateOutcome.Drained, await running.WaitAsync(TimeSpan.FromSeconds(2), Ct));
        Assert.False(wokenBySignal);
    }
}
