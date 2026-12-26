using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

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
        var startedAtUtc = clock.GetUtcNow().UtcDateTime;
        try
        {
            await StartAsync(bootstrap, recorded, clock);
            clock.Advance(TimeSpan.FromMinutes(5));
            for (var queue = 0; queue < 10; queue++) bootstrap.RecoverAfterReconnection();
            await clock.WaitForTimerAsync(Ct);
            clock.Advance(BackgroundWakeupBootstrap.ReconnectionDelay - TimeSpan.FromSeconds(1));
            Assert.Single(recorded.Runs);
            clock.Advance(TimeSpan.FromSeconds(1));
            await recorded.WaitAsync(2, Ct);

            clock.Advance(TimeSpan.FromMinutes(5));
            await Task.Delay(TimeSpan.FromMilliseconds(300), Ct);
            bootstrap.RecoverAfterReconnection();
            await clock.WaitForTimerAsync(Ct);
            clock.Advance(BackgroundWakeupBootstrap.ReconnectionDelay);
            await recorded.WaitAsync(3, Ct);
        }
        finally
        {
            await StopAsync(bootstrap);
        }

        // Cada una recibe la hora en que volvió: lo publicado antes pudo perderse con la cola.
        Assert.Equal([startedAtUtc, startedAtUtc.AddMinutes(5), startedAtUtc.AddMinutes(10.5)], recorded.Runs);
    }

    /// <summary>De punta a punta: a esta copia se le corta RabbitMQ y, cuando sus colas se vuelven a suscribir, sale la pasada.</summary>
    [Fact]
    public async Task A_copy_that_loses_rabbit_runs_the_rescue_when_its_queues_subscribe_again()
    {
        var broker = new Uri(factory.DispatchSettings.Single(setting => setting.Key == "ConnectionStrings:file-broker").Value!);
        await using var proxy = TcpFaultProxy.Start(broker.Host, broker.Port);
        using var recorded = new RecordingParticipant();
        using var clock = new ObservedClock(TimeProvider.System.GetUtcNow());
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:file-broker", new UriBuilder(broker) { Host = "127.0.0.1", Port = proxy.Port }.Uri.AbsoluteUri);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IBackgroundSafetyNetParticipant>(recorded);
                services.Replace(ServiceDescriptor.Singleton(provider =>
                    ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(provider, (TimeProvider)clock)));
            });
        });
        var bootstrap = host.Services.GetRequiredService<BackgroundWakeupBootstrap>();
        var health = host.Services.GetRequiredService<RabbitMqHealthCheck>();
        try
        {
            await StartAsync(bootstrap, recorded, clock);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
            limit.CancelAfter(TimeSpan.FromSeconds(30));
            while ((await health.CheckHealthAsync(new HealthCheckContext(), Ct)).Status != HealthStatus.Healthy) await Task.Delay(50, limit.Token);

            Assert.NotEqual(0, proxy.CutAll());
            await clock.WaitForTimerAsync(Ct);
            Assert.Single(recorded.Runs);
            clock.Advance(BackgroundWakeupBootstrap.ReconnectionDelay);
            await recorded.WaitAsync(2, Ct);
        }
        finally
        {
            await StopAsync(bootstrap);
        }
    }

    /// <summary>
    /// La pasada que otra copia tiene en curso pudo mirar antes de que se perdiera la cola: la que pide el corte espera y hace la suya.
    /// </summary>
    [Fact]
    public async Task The_rescue_after_a_cut_waits_for_the_one_another_copy_is_running()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var recorded = new RecordingParticipant(number => number == 1 ? release.Task.WaitAsync(TimeSpan.FromSeconds(60), Ct) : Task.CompletedTask);
        await using var host = HostWith(recorded);
        using var clock = new ObservedClock(TimeProvider.System.GetUtcNow());
        var skipped = new SkippedSignal();
        using var running = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services);
        using var cut = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services, (TimeProvider)clock, skipped);
        try
        {
            await running.StartAsync(Ct);
            await recorded.WaitAsync(1, Ct);
            await cut.StartAsync(Ct);
            await skipped.Skipped.WaitAsync(TimeSpan.FromSeconds(20), Ct);
            await clock.WaitForTimerAsync(Ct);
            cut.RecoverAfterReconnection();
            await clock.WaitForTimerAsync(Ct);
            clock.Advance(BackgroundWakeupBootstrap.ReconnectionDelay);
            await clock.WaitForTimerAsync(Ct);
            Assert.Single(recorded.Runs);

            release.SetResult();
            await StopAsync(running);
            clock.Advance(BackgroundWakeupBootstrap.ReconnectionDelay * 2);
            await recorded.WaitAsync(2, Ct);
        }
        finally
        {
            release.TrySetResult();
            await StopAsync(running, cut);
        }

        Assert.NotNull(recorded.Runs[1]);
    }

    /// <summary>
    /// La base no contesta cuando la copia arranca: sin repetir la pasada, lo que tocaba en ese rato quedaría así hasta el próximo arranque.
    /// Una falla propia de quien rescata no se repite: daría lo mismo cada vez.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_rescue_that_the_database_cuts_is_repeated_until_one_finishes(bool databaseDown)
    {
        using var recorded = new RecordingParticipant(number => number > 2 ? Task.CompletedTask : Task.FromException(databaseDown
            ? new InvalidOperationException("EF", new NpgsqlException("down", new IOException()))
            : new InvalidOperationException("bug")));
        await using var host = HostWith(recorded);
        using var clock = new ObservedClock(TimeProvider.System.GetUtcNow());
        using var bootstrap = ActivatorUtilities.CreateInstance<BackgroundWakeupBootstrap>(host.Services, (TimeProvider)clock);
        var startedAtUtc = clock.GetUtcNow().UtcDateTime;
        try
        {
            await StartAsync(bootstrap, recorded, clock);
            if (databaseDown)
            {
                Assert.Equal(BackgroundWakeupBootstrap.ReconnectionDelay, clock.LastWait);
                clock.Advance(BackgroundWakeupBootstrap.ReconnectionDelay);
                await recorded.WaitAsync(2, Ct);
                await clock.WaitForTimerAsync(Ct);
                Assert.Equal(BackgroundWakeupBootstrap.ReconnectionDelay * 2, clock.LastWait);
                clock.Advance(BackgroundWakeupBootstrap.ReconnectionDelay * 2);
                await recorded.WaitAsync(3, Ct);
                await clock.WaitForTimerAsync(Ct);
            }

            // Ya no la repite: lo próximo que espera es la pasada de una hora después.
            Assert.Equal(BackgroundWakeupBootstrap.PreviousVersionMargin, clock.LastWait);
        }
        finally
        {
            await StopAsync(bootstrap);
        }

        Assert.Equal(Enumerable.Repeat<DateTime?>(startedAtUtc, databaseDown ? 3 : 1), recorded.Runs);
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
        var startedAtUtc = clock.GetUtcNow().UtcDateTime;
        try
        {
            await StartAsync(bootstrap, recorded, clock);
            clock.Advance(BackgroundWakeupBootstrap.PreviousVersionMargin - TimeSpan.FromSeconds(1));
            Assert.Single(recorded.Runs);
            clock.Advance(TimeSpan.FromSeconds(1));
            await recorded.WaitAsync(2, Ct);
            // Con esa termina: no queda esperando ninguna otra.
            await bootstrap.StartupPasses.WaitAsync(TimeSpan.FromSeconds(20), Ct);
        }
        finally
        {
            await StopAsync(bootstrap);
        }

        Assert.Equal([startedAtUtc, null], recorded.Runs);
    }

    // Terminó la pasada del arranque y la copia ya espera la siguiente.
    private static async Task StartAsync(BackgroundWakeupBootstrap bootstrap, RecordingParticipant recorded, ObservedClock clock)
    {
        await bootstrap.StartAsync(Ct);
        await recorded.WaitAsync(1, Ct);
        await clock.WaitForTimerAsync(Ct);
    }

    private static async Task StopAsync(params BackgroundWakeupBootstrap[] bootstraps)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await Task.WhenAll(bootstraps.Select(bootstrap => bootstrap.StopAsync(timeout.Token)));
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

        /// <summary>Lo que espera el último que se quedó esperando.</summary>
        internal TimeSpan LastWait { get; private set; }

        internal async Task WaitForTimerAsync(CancellationToken ct) => Assert.True(await timers.WaitAsync(TimeSpan.FromSeconds(20), ct));

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            LastWait = dueTime;
            timers.Release();
            return timer;
        }

        public void Dispose() => timers.Dispose();
    }

    // Anota la hora que recibe cada pasada y, si la prueba lo pide, la demora o la corta.
    private sealed class RecordingParticipant(Func<int, Task>? onRun = null) : IBackgroundSafetyNetParticipant, IDisposable
    {
        private readonly ConcurrentQueue<DateTime?> runs = new();
        private readonly SemaphoreSlim arrived = new(0);

        internal DateTime?[] Runs => [.. runs];

        internal async Task WaitAsync(int expected, CancellationToken ct)
        {
            while (runs.Count < expected) Assert.True(await arrived.WaitAsync(TimeSpan.FromSeconds(20), ct));
        }

        public Task RunAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
        {
            runs.Enqueue(startedAtUtc);
            arrived.Release();
            return onRun?.Invoke(runs.Count) ?? Task.CompletedTask;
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
