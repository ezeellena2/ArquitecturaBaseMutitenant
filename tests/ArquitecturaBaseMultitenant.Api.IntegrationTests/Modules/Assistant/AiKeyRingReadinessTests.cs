using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed class AiKeyRingReadinessTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_cold_burst_shares_one_check_even_when_the_first_waiter_leaves(bool mismatch)
    {
        var ct = TestContext.Current.CancellationToken;
        var probe = new Control();
        await using var services = new ServiceCollection().AddScoped<IAiKeyRingControlService>(_ => probe).BuildServiceProvider();
        var ring = new AiKeyRingReadiness(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<AiKeyRingReadiness>.Instance);
        using var first = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var initiating = ring.CheckAsync(first.Token);
        var others = Enumerable.Range(0, 47).Select(_ => ring.MatchesAsync(ct)).ToArray();
        var ids = mismatch ? new[] { Guid.NewGuid() } : Array.Empty<Guid>();
        try
        {
            first.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => initiating.WaitAsync(TimeSpan.FromSeconds(3), ct));
            Assert.Equal(1, probe.Calls);
        }
        finally
        {
            probe.Response.TrySetResult(ids);
        }

        Assert.All(await Task.WhenAll(others), ready => Assert.Equal(!mismatch, ready));
        Assert.Equal(ids, await ring.CheckAsync(ct));
        Assert.Equal(1, probe.Calls);
    }

    [Fact]
    public async Task An_unavailable_database_fails_the_whole_wave_closed_but_allows_a_new_check()
    {
        var ct = TestContext.Current.CancellationToken;
        var probe = new Control();
        await using var services = new ServiceCollection().AddScoped<IAiKeyRingControlService>(_ => probe).BuildServiceProvider();
        var ring = new AiKeyRingReadiness(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<AiKeyRingReadiness>.Instance);
        var waiting = Enumerable.Range(0, 20).Select(_ => ring.MatchesAsync(ct)).ToArray();
        probe.Response.SetException(new TimeoutException());
        Assert.All(await Task.WhenAll(waiting), ready => Assert.False(ready));
        Assert.Equal(1, probe.Calls);
        probe.Response = new(TaskCreationOptions.RunContinuationsAsynchronously);
        probe.Response.SetResult([]);
        Assert.True(await ring.MatchesAsync(ct));
        Assert.Equal(2, probe.Calls);
    }

    private sealed class Control : IAiKeyRingControlService
    {
        private int calls;
        internal int Calls => Volatile.Read(ref calls);
        internal TaskCompletionSource<IReadOnlyList<Guid>> Response { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<Result<IReadOnlyList<Guid>>> CheckAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref calls);
            return Result.Success(await Response.Task.WaitAsync(ct));
        }
    }
}
