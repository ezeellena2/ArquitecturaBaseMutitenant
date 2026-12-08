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
}
