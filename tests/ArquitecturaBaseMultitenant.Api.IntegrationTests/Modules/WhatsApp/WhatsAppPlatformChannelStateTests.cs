using System.Net.Http.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// B17 (KAN-425, ADR 0076): el estado en memoria del canal de Plataforma carga una vez en el arranque, no sondea en reposo
/// y relee de forma asíncrona (una sola relectura en vuelo, sin arrastrar <see cref="ExecutionContext"/>) cuando una lectura
/// de <see cref="WhatsAppPlatformChannelState.Current"/> supera <see cref="WhatsAppOptions.ChannelRefreshSeconds"/>.
/// </summary>
public sealed class WhatsAppPlatformChannelStateTests
{
    private static readonly AsyncLocal<Guid?> AmbientCallerMarker = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_methods_load_the_platform_number_without_the_startup_service()
    {
        await using var factory = new ApiFactory { BackgroundJobs = false };
        await factory.InitializeAsync();
        await using var host = factory.WithWebHostBuilder(builder => builder
            .UseSetting("WhatsApp:PhoneNumberId", "fixture-cold-number")
            .UseSetting("WhatsApp:BusinessAccountId", "fixture-waba")
            .UseSetting("WhatsApp:DisplayPhoneNumber", "+5491100000001")
            .UseSetting("WhatsApp:AccessToken", "fixture-token"));
        using var client = host.CreateClient();
        Assert.False(host.Services.GetRequiredService<IWhatsAppAvailability>().IsEnabled);

        var response = await client.GetFromJsonAsync<LoginMethodsResponse>("/api/auth/methods", Ct);

        var channel = Assert.Single(response!.Channels, channel => channel.Key == "whatsapp");
        Assert.Equal("+5491100000001", channel.ContactPhone);
        Assert.True(host.Services.GetRequiredService<IWhatsAppAvailability>().IsEnabled);
    }

    [Fact]
    public async Task Concurrent_cold_reads_share_one_async_load_and_health_only_reads_the_snapshot()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        var bootstrap = new RecordingBootstrapService();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = new ControlledChannelReader
        {
            Row = new WhatsAppPlatformChannelRow(Guid.NewGuid(), "plat-1", "+5491100000001", WhatsAppNumberStatus.Connected, true),
            OnReadAsync = async () =>
            {
                entered.SetResult();
                await release.Task.WaitAsync(Ct);
            },
        };
        await using var provider = BuildProvider(clock, reader, bootstrap, refreshSeconds: 30);
        var cache = provider.GetRequiredService<IWhatsAppChannelCache>();
        var first = cache.GetCurrentAsync(Ct).AsTask();
        await entered.Task.WaitAsync(Ct);
        var second = cache.GetCurrentAsync(Ct).AsTask();
        try
        {
            Assert.False(first.IsCompleted);
            Assert.False(second.IsCompleted);
            Assert.False(provider.GetRequiredService<IWhatsAppAvailability>().IsEnabled);
            Assert.Equal(1, reader.ReadCalls);
        }
        finally
        {
            release.SetResult();
        }

        var snapshots = await Task.WhenAll(first, second);
        Assert.All(snapshots, snapshot => Assert.Equal("plat-1", snapshot?.PhoneNumberId));
        Assert.Equal(1, reader.ReadCalls);
        Assert.Equal(1, bootstrap.EnsureCalls);
    }

    [Fact]
    public async Task Startup_bootstrap_loads_once_and_idle_host_performs_zero_background_queries()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        var bootstrap = new RecordingBootstrapService();
        var reader = new ControlledChannelReader
        {
            Row = new WhatsAppPlatformChannelRow(Guid.NewGuid(), "plat-1", "+5491100000001", WhatsAppNumberStatus.Connected, true),
        };

        await using var provider = BuildProvider(clock, reader, bootstrap, refreshSeconds: 30);
        var hostedServices = provider.GetServices<IHostedService>().ToArray();

        foreach (var service in hostedServices)
        {
            await service.StartAsync(Ct);
        }

        try
        {
            Assert.Equal(1, bootstrap.EnsureCalls);
            Assert.Equal(1, reader.ReadCalls);

            var state = provider.GetRequiredService<WhatsAppPlatformChannelState>();

            // Lectura dentro del plazo: devuelve el valor cargado sin consultar la base.
            clock.Advance(TimeSpan.FromSeconds(29));
            Assert.Equal("plat-1", state.Current?.PhoneNumberId);
            Assert.Equal(1, reader.ReadCalls);

            // En reposo (sin leer Current): aunque pasen 10 minutos, no hay ningún bucle ni consulta de fondo.
            clock.Advance(TimeSpan.FromMinutes(10));
            await Task.Delay(50, Ct);
            Assert.Equal(1, reader.ReadCalls);
        }
        finally
        {
            foreach (var service in hostedServices)
            {
                await service.StopAsync(Ct);
            }
        }
    }

    [Fact]
    public async Task Stale_read_returns_current_snapshot_and_triggers_single_flight_refresh_that_updates_next_read()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        var bootstrap = new RecordingBootstrapService();
        var channelId = Guid.NewGuid();
        var initialRow = new WhatsAppPlatformChannelRow(channelId, "plat-old", "+5491100000001", WhatsAppNumberStatus.Connected, true);
        var updatedRow = new WhatsAppPlatformChannelRow(channelId, "plat-new", "+5491100000002", WhatsAppNumberStatus.PaymentMissing, false);
        var reader = new ControlledChannelReader { Row = initialRow };

        await using var provider = BuildProvider(clock, reader, bootstrap, refreshSeconds: 30);
        var state = provider.GetRequiredService<WhatsAppPlatformChannelState>();
        await state.LoadAsync(Ct);
        Assert.Equal(1, reader.ReadCalls);

        // Otra copia actualiza el canal en la base y pasa el plazo de ChannelRefreshSeconds.
        var enteredRefresh = new TaskCompletionSource<Guid?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRefresh = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        reader.Row = updatedRow;
        reader.OnReadAsync = async () =>
        {
            enteredRefresh.TrySetResult(AmbientCallerMarker.Value);
            await releaseRefresh.Task.WaitAsync(Ct);
        };

        clock.Advance(TimeSpan.FromSeconds(30));

        // 16 lecturas concurrentes con un AsyncLocal activo: todas vuelven al instante con el snapshot vigente,
        // se lanza una sola relectura en segundo plano y no hereda el AsyncLocal del llamador.
        var callerId = Guid.NewGuid();
        AmbientCallerMarker.Value = callerId;
        WhatsAppPlatformChannelRow?[] snapshots;
        try
        {
            snapshots = await Task.WhenAll(Enumerable.Range(0, 16).Select(_ => Task.Run(() => state.Current, Ct)));
        }
        finally
        {
            AmbientCallerMarker.Value = null;
        }

        Assert.All(snapshots, row => Assert.Equal("plat-old", row?.PhoneNumberId));
        var capturedAmbient = await enteredRefresh.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Null(capturedAmbient);
        Assert.Equal(2, reader.ReadCalls);

        reader.OnReadAsync = null;
        releaseRefresh.SetResult();

        // Espera breve a que termine de escribir el resultado en memoria; la lectura siguiente ya ve el cambio de la otra copia.
        var deadline = StopwatchTimestamp() + TimeSpan.FromSeconds(5).Ticks;
        while (state.Current?.PhoneNumberId != "plat-new" && StopwatchTimestamp() < deadline)
        {
            await Task.Delay(10, Ct);
        }

        Assert.Equal("plat-new", state.Current?.PhoneNumberId);
        Assert.Equal(WhatsAppNumberStatus.PaymentMissing, state.Current?.Status);
        Assert.Equal(2, reader.ReadCalls);

        // Lecturas posteriores dentro del nuevo plazo no disparan otra consulta.
        clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal("plat-new", state.Current?.PhoneNumberId);
        Assert.Equal(2, reader.ReadCalls);
    }

    private static long StopwatchTimestamp() => TimeProvider.System.GetUtcNow().UtcTicks;

    private static ServiceProvider BuildProvider(
        FakeTimeProvider clock,
        ControlledChannelReader reader,
        RecordingBootstrapService bootstrap,
        int refreshSeconds)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WhatsApp:PhoneNumberId"] = "plat-1",
            ["WhatsApp:AccessToken"] = "fixture-token",
            ["WhatsApp:AppSecret"] = "fixture-secret",
            ["WhatsApp:VerifyToken"] = "fixture-verify",
            ["WhatsApp:ChannelRefreshSeconds"] = refreshSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
        }).Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<TimeProvider>(clock);
        WhatsAppInfrastructureModule.AddWhatsAppModule(services, configuration);
        services.RemoveAll<IWhatsAppChannelReader>();
        services.AddScoped<IWhatsAppChannelReader>(_ => reader);
        services.RemoveAll<IWhatsAppChannelBootstrapService>();
        services.AddScoped<IWhatsAppChannelBootstrapService>(_ => bootstrap);
        return services.BuildServiceProvider();
    }

    private sealed class RecordingBootstrapService : IWhatsAppChannelBootstrapService
    {
        private int ensureCalls;

        public int EnsureCalls => Volatile.Read(ref ensureCalls);

        public Task<Result> EnsurePlatformAsync(WhatsAppPlatformConfiguration configuration, CancellationToken ct)
        {
            Interlocked.Increment(ref ensureCalls);
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class ControlledChannelReader : IWhatsAppChannelReader
    {
        private int readCalls;

        public int ReadCalls => Volatile.Read(ref readCalls);

        public WhatsAppPlatformChannelRow? Row { get; set; }

        public Func<Task>? OnReadAsync { get; set; }

        public async Task<WhatsAppPlatformChannelRow?> FindPlatformStateAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref readCalls);
            if (OnReadAsync is { } hook)
            {
                await hook();
            }

            return Row;
        }

        public Task<PagedResult<WhatsAppNumberResponse>> ListOrganizationAsync(WhatsAppNumberListRequest request, DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppNumberResponse?> FindOrganizationAsync(Guid id, DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOrganizationAsync(WhatsAppNumberStatus? status, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppNumberPendingRow>> ListPaymentMissingAsync(int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppPlatformNumberRow?> FindPlatformAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsActiveAsync(string phoneNumberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppDueWaitingNoticesRow> FindDueWaitingNoticeTargetsAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueBroadcastsAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationIdsWithDueFlowDeprecationsAsync(DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListAccountNumbersAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppInboundChannel?> FindInboundAsync(Guid? channelId, string phoneNumberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppSendingChannelRow?> FindSendingAsync(Guid? channelId, string phoneNumberId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListTemplateAccountsAsync(bool platform, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WhatsAppTemplateAccountRow>> ListPendingTemplateAccountsAsync(IReadOnlyCollection<Guid> organizationsWithMissing, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> ListOrganizationsWithMissingTemplatesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasActiveAccountAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WhatsAppWabaOwnerRow?> FindWabaOwnerAsync(string wabaId, CancellationToken ct) => throw new NotSupportedException();
    }
}
