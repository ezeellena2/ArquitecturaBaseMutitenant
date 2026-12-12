using ArquitecturaBaseMultitenant.Infrastructure.Caching;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Caching;

/// <summary>
/// Las generaciones de un pedido (KAN-470): una carga que termina sincrónica no puede quedar como «en curso», o la lectura
/// siguiente del mismo pedido con otros tags espera para siempre (el cuelgue del CI del 12/12).
/// </summary>
public sealed class SharedCacheRequestMemoTests
{
    [Fact]
    public async Task A_load_that_finishes_synchronously_lets_the_next_read_load_its_own_tags()
    {
        var memo = new SharedCache.RequestGenerationMemo();
        var loads = 0;
        string[]? requested = null;
        Task Load(string[] tags)
        {
            loads++;
            lock (memo.Sync)
            {
                foreach (var tag in tags) memo.Versions[tag] = 1;
                memo.Prefetched = true;
                memo.InFlight = null;
            }

            return Task.CompletedTask;
        }

        var ct = TestContext.Current.CancellationToken;
        await SharedCache.ReadMemoizedAsync(memo, ["a"], () => requested = ["a"], Load, ct).WaitAsync(TimeSpan.FromSeconds(5), ct);
        await SharedCache.ReadMemoizedAsync(memo, ["b"], () => requested = ["b"], Load, ct).WaitAsync(TimeSpan.FromSeconds(5), ct);

        Assert.Equal(2, loads);
        Assert.Equal(["b"], requested!);
        Assert.Null(memo.InFlight);
    }

    [Fact]
    public async Task A_read_waits_for_the_load_in_flight_instead_of_starting_another()
    {
        var memo = new SharedCache.RequestGenerationMemo();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        async Task Load(string[] tags)
        {
            loads++;
            await gate.Task;
            lock (memo.Sync)
            {
                foreach (var tag in tags) memo.Versions[tag] = 2;
                memo.InFlight = null;
            }
        }

        var ct = TestContext.Current.CancellationToken;
        var first = SharedCache.ReadMemoizedAsync(memo, ["a"], () => ["a"], Load, ct);
        var second = SharedCache.ReadMemoizedAsync(memo, ["a"], () => ["a"], Load, ct);
        gate.SetResult();

        Assert.Equal(await first.WaitAsync(TimeSpan.FromSeconds(5), ct), await second.WaitAsync(TimeSpan.FromSeconds(5), ct));
        Assert.Equal(1, loads);
    }
}
