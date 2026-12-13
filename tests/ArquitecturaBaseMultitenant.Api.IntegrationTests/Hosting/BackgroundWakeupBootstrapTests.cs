using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// KAN-712: el despertador del arranque no frena a la copia que arranca. La red de seguridad corre en segundo plano, y una
/// sola vez entre las copias que arrancan juntas: toma el mismo lock que la red periódica.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class BackgroundWakeupBootstrapTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_slow_rescue_does_not_hold_the_start_and_the_copy_answers_health()
    {
        var slow = new SlowParticipant();
        await using var host = HostWith(slow);
        using var client = host.CreateClient();
        var bootstrap = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services);

        await bootstrap.StartAsync(Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct);
        await slow.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        using var health = await client.GetAsync("/health", Ct);

        Assert.True(health.IsSuccessStatusCode, $"/health respondió {(int)health.StatusCode} con el rescate en curso.");
        slow.Release();
        await bootstrap.StopAsync(Ct);
        Assert.Equal(1, slow.Runs);
    }

    [Fact]
    public async Task Two_copies_that_start_together_run_the_rescue_once()
    {
        var slow = new SlowParticipant();
        await using var host = HostWith(slow);
        var first = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services);
        var second = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services);

        var starts = Task.WhenAll(first.StartAsync(Ct), second.StartAsync(Ct));
        await slow.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await Task.Delay(TimeSpan.FromSeconds(1), Ct);

        Assert.Equal(1, slow.Runs);
        slow.Release();
        await starts.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await Task.WhenAll(first.StopAsync(Ct), second.StopAsync(Ct)).WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.Equal(1, slow.Runs);
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> HostWith(SlowParticipant slow) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IBackgroundSafetyNetParticipant>(slow)));

    // Un rescate que tarda hasta que el test lo suelta.
    private sealed class SlowParticipant : IBackgroundSafetyNetParticipant
    {
        private readonly TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int runs;

        internal Task Entered => entered.Task;
        internal int Runs => Volatile.Read(ref runs);

        internal void Release() => released.TrySetResult();

        public async Task RunAsync(bool isStartup, CancellationToken cancellationToken)
        {
            if (!isStartup) return;
            Interlocked.Increment(ref runs);
            entered.TrySetResult();
            await released.Task.WaitAsync(cancellationToken);
        }
    }
}
