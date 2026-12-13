using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// KAN-678: el trabajo de un ciclo exclusivo se corta cuando su lugar se pierde mientras corre (la renovación encontró la
/// clave vencida o de otro): otra copia ya puede haberlo tomado y no corren las dos a la vez.
/// </summary>
public sealed class ExclusiveCycleLeaseTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_cycle_whose_slot_is_lost_cancels_its_work()
    {
        var slots = new OneSlot();
        var cycle = new ExclusiveCycle(slots, "prueba", 1, TimeSpan.FromHours(1), TimeProvider.System);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var run = cycle.TryRunAsync(async token =>
        {
            started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
        }, Ct);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await slots.Taken!.LoseAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(10), Ct));
        Assert.True(slots.Taken.Released);
    }

    private sealed class OneSlot : IExclusiveSlots
    {
        internal LosableSlot? Taken { get; private set; }

        public Task<IExclusiveSlot?> TryTakeAsync(string scope, Guid holderId, CancellationToken cancellationToken)
        {
            Taken = new LosableSlot();
            return Task.FromResult<IExclusiveSlot?>(Taken);
        }
    }

    private sealed class LosableSlot : IExclusiveSlot
    {
        private readonly CancellationTokenSource _lost = new();

        public bool IsLeaseLost => _lost.IsCancellationRequested;

        public CancellationToken LeaseLost => _lost.Token;

        internal bool Released { get; private set; }

        internal Task LoseAsync() => _lost.CancelAsync();

        public ValueTask DisposeAsync()
        {
            Released = true;
            _lost.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
