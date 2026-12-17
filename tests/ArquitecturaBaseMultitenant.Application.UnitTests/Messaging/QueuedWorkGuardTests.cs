using ArquitecturaBaseMultitenant.Application.Common;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Messaging;

public sealed class QueuedWorkGuardTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Work_and_closure_stop_on_lost_ownership_or_caller_cancellation(bool loseSlot)
    {
        using var owner = new CancellationTokenSource();
        using var caller = new CancellationTokenSource();
        await using var slot = new Slot(owner.Token);
        using var held = slot.LinkUntilLeaseLost(caller.Token);
        Assert.False(held.IsCancellationRequested);
        await (loseSlot ? owner : caller).CancelAsync();
        Assert.True(held.IsCancellationRequested);
        Assert.Equal(loseSlot, slot.IsLeaseLost);
        Assert.NotEqual(loseSlot, caller.IsCancellationRequested);
    }

    private sealed class Slot(CancellationToken lost) : IExclusiveSlot
    {
        public bool IsLeaseLost => lost.IsCancellationRequested;
        public CancellationToken LeaseLost => lost;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
