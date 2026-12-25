using System.Data.Common;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// KAN-77: comprueba readiness real de PostgreSQL (<c>SELECT 1</c> con timeout corto de 2 s y un pool de una conexión),
/// liveness independiente, degradación de Redis (ADR 0058), también cuando no contesta, chequeo de WhatsApp sin consultas a la base y caché HTTP de
/// 2 s en <c>/health</c> por instancia del host sin cachear <see cref="HealthCheckService"/> directo, con un tope de 5 s
/// para la actualización compartida. Los plazos corren con <see cref="FakeTimeProvider"/>.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class HealthCheckTests(ApiFactory factory)
{
    private const string DeadRedis = "127.0.0.1:1";

    // Solo para no colgar la corrida si el plazo no corta: ninguna aserción depende del reloj real.
    private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Liveness_endpoint_responds_ok()
    {
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/alive", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    /// <summary>
    /// ADR 0058: sin Redis la copia sigue en el tráfico, así que el chequeo de la caché falla en Degraded, que responde
    /// 200, también cuando lanza una excepción que no atrapa. No va en liveness.
    /// </summary>
    [Fact]
    public void A_redis_failure_degrades_readiness_and_stays_out_of_liveness()
    {
        var cache = factory.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Single(registration => registration.Name == "cache");

        Assert.Equal(HealthStatus.Degraded, cache.FailureStatus);
        Assert.DoesNotContain("live", cache.Tags);
    }

    [Fact]
    public void Database_check_is_unhealthy_on_failure_and_stays_out_of_liveness()
    {
        var database = factory.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Single(registration => registration.Name == PostgresHealthCheck.Name);

        Assert.Equal(HealthStatus.Unhealthy, database.FailureStatus);
        Assert.DoesNotContain("live", database.Tags);
    }

    [Fact]
    public void Database_check_keeps_a_pool_of_one_connection()
    {
        var dataSource = factory.Services.GetRequiredService<NpgsqlDataSource>();

        Assert.Equal(1, new NpgsqlConnectionStringBuilder(dataSource.ConnectionString).MaxPoolSize);
    }

    [Fact]
    public async Task Readiness_returns_200_degraded_when_only_redis_is_down()
    {
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.UseSetting("ConnectionStrings:cache", DeadRedis));
        using var client = CreateClient(host);

        using var alive = await client.GetAsync("/alive", Ct);
        using var health = await client.GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.OK, alive.StatusCode);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal("Degraded", await health.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Readiness_returns_503_when_postgres_fails_and_liveness_stays_ok()
    {
        const string SecretConnection = "Host=127.0.0.1;Port=1;Database=health_probe;Username=mt_app;Password=super-secret-pg-pwd";
        await using var deadSource = NpgsqlDataSource.Create(SecretConnection);

        var directResult = await new PostgresHealthCheck(deadSource, TimeProvider.System).CheckHealthAsync(new HealthCheckContext(), Ct);
        Assert.Equal(HealthStatus.Unhealthy, directResult.Status);
        Assert.Null(directResult.Exception);
        Assert.DoesNotContain("super-secret-pg-pwd", directResult.Description ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("Host=", directResult.Description ?? string.Empty, StringComparison.Ordinal);

        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:cache", DeadRedis);
            builder.ConfigureTestServices(services =>
                services.Replace(ServiceDescriptor.Singleton(_ => NpgsqlDataSource.Create(SecretConnection))));
        });
        using var client = CreateClient(host);

        using var alive = await client.GetAsync("/alive", Ct);
        using var health = await client.GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.OK, alive.StatusCode);
        Assert.Equal("Healthy", await alive.Content.ReadAsStringAsync(Ct));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
        Assert.Equal("Unhealthy", await health.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>
    /// Un servidor que acepta la conexión TCP y nunca contesta: el sondeo queda colgado en el arranque de Npgsql y solo lo
    /// corta el plazo de 2 s del <see cref="TimeProvider"/> del contenedor. El Timeout propio de Npgsql queda muy por
    /// encima de <see cref="HangGuard"/>: si el plazo dejara de cortar, el test vence en lugar de pasar con el 503 que
    /// daría el driver por su cuenta.
    /// </summary>
    [Fact]
    public async Task Readiness_cuts_the_database_probe_after_two_seconds_when_postgres_hangs()
    {
        await using var server = new HangingTcpServer(Ct);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        var hangingConnection = $"Host=127.0.0.1;Port={server.Port};Database=health_probe;Username=mt_app;Password=test;Timeout=120";
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                services.Replace(ServiceDescriptor.Singleton(_ => NpgsqlDataSource.Create(hangingConnection)));
            }));
        using var client = CreateClient(host);

        var pending = client.GetAsync("/health", Ct);
        await server.Accepted.WaitAsync(HangGuard, Ct);

        clock.Advance(TimeSpan.FromMilliseconds(1900));
        Assert.False(pending.IsCompleted);

        clock.Advance(TimeSpan.FromMilliseconds(100));
        using var health = await pending.WaitAsync(HangGuard, Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
        Assert.Equal("Unhealthy", await health.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>
    /// ADR 0058: un Redis que acepta la conexión y nunca contesta, con un timeout de conexión más largo que el tope de 5 s
    /// de <c>/health</c> (en Development son 5 s), no saca la copia del tráfico. El chequeo de la caché se corta solo a los
    /// 2 s del <see cref="TimeProvider"/> y degrada. Sin ese plazo propio, el tope de 5 s respondería 503; acá el timeout
    /// de conexión supera a <see cref="HangGuard"/>, así que el test vence.
    /// </summary>
    [Fact]
    public async Task Cache_check_degrades_after_two_seconds_when_redis_hangs()
    {
        await using var server = new HangingTcpServer(Ct);
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        await using var connection = new RedisConnection(Options.Create(new CacheOptions
        {
            Environment = "test",
            ConnectionString = $"127.0.0.1:{server.Port}",
            ConnectTimeoutMilliseconds = 60_000,
        }));
        var check = new RedisHealthCheck(connection, clock);
        var context = new HealthCheckContext
        {
            Registration = new HealthCheckRegistration("cache", check, HealthStatus.Degraded, tags: null),
        };

        try
        {
            var pending = check.CheckHealthAsync(context, Ct);
            await server.Accepted.WaitAsync(HangGuard, Ct);

            clock.Advance(TimeSpan.FromMilliseconds(1900));
            Assert.False(pending.IsCompleted);

            clock.Advance(TimeSpan.FromMilliseconds(100));
            var result = await pending.WaitAsync(HangGuard, Ct);

            Assert.Equal(HealthStatus.Degraded, result.Status);
        }
        finally
        {
            // La conexión colgada se cierra cuando termina de fallar, sin esperar acá su timeout.
            _ = connection.GetAsync().ContinueWith(
                static connecting => connecting.Result.Dispose(),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default);
        }
    }

    [Fact]
    public void Database_check_pools_its_one_connection_whatever_pooling_the_app_connection_asks_for()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:appdb"] = "Host=127.0.0.1;Port=1;Database=health_probe;Username=mt_app;Password=test;Pooling=false;Minimum Pool Size=2",
            })
            .Build();
        using var provider = new ServiceCollection()
            .AddSingleton(TimeProvider.System)
            .AddLogging()
            .AddPersistence(configuration)
            .BuildServiceProvider();

        var pool = new NpgsqlConnectionStringBuilder(provider.GetRequiredService<NpgsqlDataSource>().ConnectionString);

        Assert.True(pool.Pooling);
        Assert.Equal(0, pool.MinPoolSize);
        Assert.Equal(1, pool.MaxPoolSize);
    }

    /// <summary>
    /// Todos los sondeos esperan la misma actualización: un check que no responde ni atiende la cancelación (el anillo de
    /// la IA con la base caída tarda de 15 a 30 s) no los deja colgados. A los 5 s del <see cref="TimeProvider"/>, 503.
    /// </summary>
    [Fact]
    public async Task Readiness_refresh_gives_up_after_five_seconds_when_a_check_hangs()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        var hanging = new HangingHealthCheck();
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                services.AddHealthChecks().AddCheck("hanging", hanging);
            }));
        using var client = CreateClient(host);

        try
        {
            var pending = client.GetAsync("/health", Ct);
            await hanging.Entered.WaitAsync(HangGuard, Ct);

            clock.Advance(TimeSpan.FromMilliseconds(4900));
            Assert.False(pending.IsCompleted);

            clock.Advance(TimeSpan.FromMilliseconds(100));
            using var health = await pending.WaitAsync(HangGuard, Ct);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, health.StatusCode);
            Assert.Equal("Unhealthy", await health.Content.ReadAsStringAsync(Ct));
        }
        finally
        {
            hanging.Release();
        }
    }

    /// <summary>
    /// Si los checks terminan en el acto, la actualización compartida igual queda publicada antes de terminar y se limpia
    /// después: pasados los 2 s, el sondeo siguiente vuelve a preguntar en lugar de quedarse con el primer resultado.
    /// </summary>
    [Fact]
    public async Task Readiness_refreshes_after_two_seconds_when_the_checks_finish_at_once()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        var healthService = new ImmediateHealthService();
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                services.Replace(ServiceDescriptor.Singleton<HealthCheckService>(healthService));
            }));
        using var client = CreateClient(host);

        using (var first = await client.GetAsync("/health", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            Assert.Equal("Healthy", await first.Content.ReadAsStringAsync(Ct));
        }

        healthService.Status = HealthStatus.Unhealthy;
        clock.Advance(TimeSpan.FromMilliseconds(2100));
        using var second = await client.GetAsync("/health", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, second.StatusCode);
        Assert.Equal("Unhealthy", await second.Content.ReadAsStringAsync(Ct));
        Assert.Equal(2, healthService.Calls);
    }

    [Fact]
    public async Task WhatsApp_health_check_reports_availability_without_querying_the_database()
    {
        var registration = factory.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Single(item => item.Name == "whatsapp");
        using var scope = factory.Services.CreateScope();
        var check = registration.Factory(scope.ServiceProvider);
        var checkType = check.GetType();
        Assert.Equal("WhatsAppHealthCheck", checkType.Name);

        var ctor = Assert.Single(checkType.GetConstructors(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
        var availabilityType = Assert.Single(ctor.GetParameters()).ParameterType;

        var enabledCheck = (IHealthCheck)ctor.Invoke([AvailabilityProxy.Create(availabilityType, enabled: true)]);
        var disabledCheck = (IHealthCheck)ctor.Invoke([AvailabilityProxy.Create(availabilityType, enabled: false)]);

        var enabledResult = await enabledCheck.CheckHealthAsync(new HealthCheckContext(), Ct);
        var disabledResult = await disabledCheck.CheckHealthAsync(new HealthCheckContext(), Ct);

        Assert.Equal(HealthStatus.Healthy, enabledResult.Status);
        Assert.Equal("WhatsApp configured.", enabledResult.Description);
        Assert.Empty(enabledResult.Data);
        Assert.Equal(HealthStatus.Healthy, disabledResult.Status);
        Assert.Equal("WhatsApp disabled.", disabledResult.Description);
        Assert.Empty(disabledResult.Data);

        var capture = new SqlOutboxProbe();
        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton(
                    availabilityType,
                    AvailabilityProxy.Create(availabilityType, enabled: true)));
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(capture));
                services.KeepOnlyHealthCheck("whatsapp");
            }));
        using var client = CreateClient(host);

        capture.StartWatching();
        var report = await host.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(item => item.Name == "whatsapp", Ct);
        Assert.Equal(HealthStatus.Healthy, report.Status);
        Assert.Equal("WhatsApp configured.", report.Entries["whatsapp"].Description);
        Assert.Empty(report.Entries["whatsapp"].Data);

        using var health = await client.GetAsync("/health", Ct);
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal("Healthy", await health.Content.ReadAsStringAsync(Ct));
        Assert.Empty(capture.OutboxCommands());
    }

    [Fact]
    public async Task Readiness_endpoint_caches_for_two_seconds_per_host_without_caching_direct_health_service()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        var counter = new ProbeCounter();
        await using var host = CreateCountedHost(clock, counter);
        using var client = CreateClient(host);

        var burst = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.GetAsync("/health", Ct)));
        foreach (var response in burst)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(Ct));
            }
        }

        Assert.Equal(1, counter.Calls);

        clock.Advance(TimeSpan.FromMilliseconds(1900));
        using (var cached = await client.GetAsync("/health", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, cached.StatusCode);
            Assert.Equal("Healthy", await cached.Content.ReadAsStringAsync(Ct));
        }

        Assert.Equal(1, counter.Calls);

        clock.Advance(TimeSpan.FromMilliseconds(200));
        using (var refreshed = await client.GetAsync("/health", Ct))
        {
            Assert.Equal(HttpStatusCode.OK, refreshed.StatusCode);
            Assert.Equal("Healthy", await refreshed.Content.ReadAsStringAsync(Ct));
        }

        Assert.Equal(2, counter.Calls);

        var directHealth = host.Services.GetRequiredService<HealthCheckService>();
        await directHealth.CheckHealthAsync(Ct);
        await directHealth.CheckHealthAsync(Ct);
        Assert.Equal(4, counter.Calls);

        var secondCounter = new ProbeCounter();
        await using var secondHost = CreateCountedHost(clock, secondCounter);
        using var secondClient = CreateClient(secondHost);
        using var secondResponse = await secondClient.GetAsync("/health", Ct);
        Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);
        Assert.Equal(1, secondCounter.Calls);
    }

    private WebApplicationFactory<Program> CreateCountedHost(FakeTimeProvider clock, ProbeCounter counter) =>
        factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                services.PostConfigure<HealthCheckServiceOptions>(options =>
                {
                    var current = options.Registrations.Single(registration => registration.Name == PostgresHealthCheck.Name);
                    // Solo se mide la caché de esta sonda. La conexión al broker tiene su propia prueba de caída y recuperación.
                    options.Registrations.Clear();
                    options.Registrations.Add(new HealthCheckRegistration(
                        current.Name,
                        provider => new CountingHealthCheck(current.Factory(provider), counter),
                        current.FailureStatus,
                        current.Tags,
                        current.Timeout));
                });
            }));

    private static HttpClient CreateClient(WebApplicationFactory<Program> host) =>
        host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

    private sealed class ProbeCounter
    {
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public void Increment() => Interlocked.Increment(ref _calls);
    }

    private sealed class CountingHealthCheck(IHealthCheck inner, ProbeCounter counter) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            counter.Increment();
            return inner.CheckHealthAsync(context, cancellationToken);
        }
    }

    /// <summary>Contesta en el acto, sin pasar por los checks registrados.</summary>
    private sealed class ImmediateHealthService : HealthCheckService
    {
        private int _calls;

        public HealthStatus Status { get; set; } = HealthStatus.Healthy;

        public int Calls => Volatile.Read(ref _calls);

        public override Task<HealthReport> CheckHealthAsync(
            Func<HealthCheckRegistration, bool>? predicate,
            CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref _calls);
            return Task.FromResult(new HealthReport(new Dictionary<string, HealthReportEntry>(), Status, TimeSpan.Zero));
        }
    }

    /// <summary>Acepta conexiones TCP y nunca contesta: el cliente queda colgado en su arranque.</summary>
    private sealed class HangingTcpServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop;
        private readonly TaskCompletionSource _accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<TcpClient> _clients = [];
        private readonly Task _accepting;

        public HangingTcpServer(CancellationToken cancellationToken)
        {
            _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _listener.Start();
            Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _accepting = AcceptAsync();
        }

        public int Port { get; }

        public Task Accepted => _accepted.Task;

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Dispose();
            await _accepting;
            foreach (var client in _clients)
            {
                client.Dispose();
            }

            _stop.Dispose();
        }

        private async Task AcceptAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    _clients.Add(await _listener.AcceptTcpClientAsync(_stop.Token));
                    _accepted.TrySetResult();
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private sealed class HangingHealthCheck : IHealthCheck
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task;

        public void Release() => _released.TrySetResult();

        // No atiende la cancelación, como un check que se queda esperando a la base.
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            _entered.TrySetResult();
            await _released.Task;
            return HealthCheckResult.Healthy();
        }
    }

    public class AvailabilityProxy : DispatchProxy
    {
        private bool _enabled;

        public static object Create(Type interfaceType, bool enabled)
        {
            var create = typeof(DispatchProxy)
                .GetMethod(nameof(DispatchProxy.Create), 2, Type.EmptyTypes)!
                .MakeGenericMethod(interfaceType, typeof(AvailabilityProxy));
            var instance = (AvailabilityProxy)create.Invoke(null, null)!;
            instance._enabled = enabled;
            return instance;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name switch
            {
                "get_IsEnabled" => _enabled,
                "get_IsWebhookEnabled" => false,
                _ => null,
            };
    }

    private sealed class SqlOutboxProbe : DbCommandInterceptor
    {
        private readonly Lock _gate = new();
        private readonly List<string> _commands = [];
        private bool _watching;

        public void StartWatching()
        {
            lock (_gate)
            {
                _commands.Clear();
                _watching = true;
            }
        }

        public string[] OutboxCommands()
        {
            lock (_gate)
            {
                return [.. _commands.Where(sql => sql.Contains("OutboxMessages", StringComparison.Ordinal))];
            }
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Record(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Record(command.CommandText);
            return ValueTask.FromResult(result);
        }

        private void Record(string sql)
        {
            lock (_gate)
            {
                if (_watching)
                {
                    _commands.Add(sql);
                }
            }
        }
    }
}
