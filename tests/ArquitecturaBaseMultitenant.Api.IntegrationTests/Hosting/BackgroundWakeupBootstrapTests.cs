using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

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
        try
        {
            await bootstrap.StartAsync(Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct);
            await slow.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct);
            using var health = await client.GetAsync("/health", Ct);

            Assert.True(health.IsSuccessStatusCode, $"/health respondió {(int)health.StatusCode} con el rescate en curso.");
            slow.Release();
        }
        finally
        {
            await StopAndDisposeAsync(slow, bootstrap);
        }

        Assert.Equal(1, slow.Runs);
    }

    [Fact]
    public async Task Two_copies_that_start_together_run_the_rescue_once()
    {
        var slow = new SlowParticipant();
        await using var host = HostWith(slow);
        // Las dos copias anotan en el mismo registro: la que encuentra el lock tomado avisa que salteó el rescate.
        var skipped = new SkippedSignal();
        var first = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services, skipped);
        var second = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services, skipped);
        try
        {
            await Task.WhenAll(first.StartAsync(Ct), second.StartAsync(Ct)).WaitAsync(TimeSpan.FromSeconds(5), Ct);
            await slow.Entered.WaitAsync(TimeSpan.FromSeconds(10), Ct);
            // La exclusión queda probada solo si la otra copia intentó el lock mientras la primera lo tenía.
            await skipped.Skipped.WaitAsync(TimeSpan.FromSeconds(10), Ct);

            Assert.Equal(1, slow.Runs);
            slow.Release();
        }
        finally
        {
            await StopAndDisposeAsync(slow, first, second);
        }

        Assert.Equal(1, slow.Runs);
    }

    // Si una aserción falla, el rescate se suelta y cada copia se detiene con tope y suelta el lock para el test siguiente.
    private static async Task StopAndDisposeAsync(SlowParticipant slow, params BackgroundWakeupBootstrap[] bootstraps)
    {
        slow.Release();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            await Task.WhenAll(bootstraps.Select(bootstrap => bootstrap.StopAsync(timeout.Token)));
        }
        finally
        {
            foreach (var bootstrap in bootstraps) bootstrap.Dispose();
        }
    }

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> HostWith(SlowParticipant slow) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<IBackgroundSafetyNetParticipant>(slow)));

    // El registro de las copias: avisa cuando una saltea el rescate porque otra tiene el lock (LogSkipped).
    private sealed class SkippedSignal : ILogger<BackgroundWakeupBootstrap>
    {
        private readonly TaskCompletionSource skipped = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal Task Skipped => skipped.Task;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (eventId.Name == "LogSkipped") skipped.TrySetResult();
        }
    }

    // Un rescate que tarda hasta que el test lo suelta.
    private sealed class SlowParticipant : IBackgroundSafetyNetParticipant
    {
        private readonly TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int runs;

        internal Task Entered => entered.Task;
        internal int Runs => Volatile.Read(ref runs);

        internal void Release() => released.TrySetResult();

        public async Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
        {
            if (startedAtUtc is null) return;
            Interlocked.Increment(ref runs);
            entered.TrySetResult();
            await released.Task.WaitAsync(cancellationToken);
        }
    }
}
