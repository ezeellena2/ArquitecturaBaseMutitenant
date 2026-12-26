using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// KAN-712: el despertador del arranque no frena a la copia que arranca. La red de seguridad corre en segundo plano, y una
/// sola vez entre las copias que arrancan juntas: toma el mismo lock que la red periódica.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class BackgroundWakeupBootstrapTests(ApiFactory factory)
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

    /// <summary>
    /// RabbitMQ volvió después de un corte: cada cola avisa y sale una sola pasada, un rato después, para que llegue primero lo que la
    /// cola conservó. Otro corte más tarde pide otra.
    /// </summary>
    [Fact]
    public async Task When_rabbit_comes_back_the_rescue_runs_once_for_all_its_queues()
    {
        using var recorded = new RecordingParticipant();
        await using var host = HostWith(recorded);
        using var clock = new ObservedClock(TimeProvider.System.GetUtcNow());
        using var bootstrap = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services, (TimeProvider)clock);
        try
        {
            for (var queue = 0; queue < 10; queue++) bootstrap.RecoverAfterReconnection();
            await clock.WaitForTimerAsync(Ct);
            clock.Advance(BackgroundWakeupBootstrap.ReconnectionDelay - TimeSpan.FromSeconds(1));
            Assert.Equal(0, recorded.LaterRuns);
            clock.Advance(TimeSpan.FromSeconds(1));
            await recorded.WaitAsync(1, Ct);

            bootstrap.RecoverAfterReconnection();
            await clock.WaitForTimerAsync(Ct);
            clock.Advance(BackgroundWakeupBootstrap.ReconnectionDelay);
            await recorded.WaitAsync(2, Ct);
        }
        finally
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await bootstrap.StopAsync(timeout.Token);
        }

        Assert.Equal(2, recorded.LaterRuns);
    }

    /// <summary>
    /// En un despliegue, la versión anterior sigue atendiendo un rato y lo que deja no tiene señal: una hora después se mira una vez más.
    /// </summary>
    [Fact]
    public async Task An_hour_after_starting_the_rescue_looks_once_more_at_what_the_previous_version_left()
    {
        using var recorded = new RecordingParticipant();
        await using var host = HostWith(recorded);
        using var clock = new ObservedClock(TimeProvider.System.GetUtcNow());
        using var bootstrap = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services, (TimeProvider)clock);
        try
        {
            await bootstrap.StartAsync(Ct);
            await recorded.Started.WaitAsync(TimeSpan.FromSeconds(20), Ct);
            await clock.WaitForTimerAsync(Ct);
            clock.Advance(BackgroundWakeupBootstrap.PreviousVersionMargin - TimeSpan.FromSeconds(1));
            Assert.Equal(0, recorded.LaterRuns);
            clock.Advance(TimeSpan.FromSeconds(1));
            await recorded.WaitAsync(1, Ct);
            clock.Advance(TimeSpan.FromDays(1));
            await Task.Delay(TimeSpan.FromMilliseconds(300), Ct);
        }
        finally
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await bootstrap.StopAsync(timeout.Token);
        }

        Assert.Equal(1, recorded.LaterRuns);
    }

    /// <summary>
    /// El que al arrancar deja en la cola su señal para una hora después no la repite en la vuelta de esa hora: si no, miraría una vez más a
    /// las dos horas y agendaría de nuevo todo lo que espera.
    /// </summary>
    private async Task AssertKeepsItsOwnLaterSignalAsync<TParticipant, TSignal>()
        where TParticipant : IBackgroundSafetyNetParticipant where TSignal : class, IQueuedMessage
    {
        var queue = new RecordingQueue();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IMessageQueue>(queue))));
        await using var scope = host.Services.CreateAsyncScope();
        var participant = Assert.Single(scope.ServiceProvider.GetServices<IBackgroundSafetyNetParticipant>().OfType<TParticipant>());

        await participant.RunAsync(TimeProvider.System.GetUtcNow().UtcDateTime, Ct);
        Assert.Contains((typeof(TSignal), (TimeSpan?)BackgroundWakeupBootstrap.PreviousVersionMargin), queue.Sent);
        queue.Sent.Clear();
        await participant.RunAsync(startedAtUtc: null, Ct);

        Assert.DoesNotContain(queue.Sent, sent => sent.Message == typeof(TSignal));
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

    private Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> HostWith(IBackgroundSafetyNetParticipant participant) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton(participant)));

    private sealed class RecordingQueue : IMessageQueue
    {
        internal ConcurrentQueue<(Type Message, TimeSpan? Delay)> Sent { get; } = new();

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
        {
            Sent.Enqueue((typeof(TMessage), null));
            return Task.CompletedTask;
        }

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage
        {
            Sent.Enqueue((typeof(TMessage), delay));
            return Task.CompletedTask;
        }
    }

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

    // El reloj de prueba solo dispara las esperas que ya empezaron: avisa cuando empieza cada una.
    private sealed class ObservedClock(DateTimeOffset now) : FakeTimeProvider(now), IDisposable
    {
        private readonly SemaphoreSlim timers = new(0);

        internal async Task WaitForTimerAsync(CancellationToken ct) => Assert.True(await timers.WaitAsync(TimeSpan.FromSeconds(20), ct));

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            timers.Release();
            return timer;
        }

        public void Dispose() => timers.Dispose();
    }

    // La pasada del arranque lleva su hora; las que se piden después, no.
    private sealed class RecordingParticipant : IBackgroundSafetyNetParticipant, IDisposable
    {
        private readonly TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly SemaphoreSlim arrived = new(0);
        private int later;

        internal Task Started => started.Task;
        internal int LaterRuns => Volatile.Read(ref later);

        internal async Task WaitAsync(int expected, CancellationToken ct)
        {
            while (LaterRuns < expected) Assert.True(await arrived.WaitAsync(TimeSpan.FromSeconds(20), ct));
        }

        public Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
        {
            if (startedAtUtc is not null)
            {
                started.TrySetResult();
                return Task.CompletedTask;
            }

            Interlocked.Increment(ref later);
            arrived.Release();
            return Task.CompletedTask;
        }

        public void Dispose() => arrived.Dispose();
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
