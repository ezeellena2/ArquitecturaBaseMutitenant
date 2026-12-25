using System.Collections.Concurrent;
using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

// El tope diario de Meta en la vuelta de cada cinco minutos, con reloj y base propios.
public sealed partial class WhatsAppBroadcastTests
{
    [Fact]
    public async Task What_did_not_fit_in_the_daily_limit_goes_out_when_places_free_up_without_asking_meta_on_every_run()
    {
        await using var app = await QuotaHost.StartAsync(limit: 3);
        // La organización le escribió ayer a tres personas y hoy suma una difusión a otras dos. Su vecina tiene lugar.
        var (tenantId, number) = await app.OrganizationAsync();
        await app.AddAsync(tenantId, contacts: 3);
        await app.RunAsync();
        await app.DeliverAsync();
        app.Clock.Advance(TimeSpan.FromHours(20));
        var waiting = await app.AddAsync(tenantId, contacts: 2);
        var (neighborId, _) = await app.OrganizationAsync();
        var neighbor = await app.AddAsync(neighborId, contacts: 1);

        app.Limits.Asked.Clear();
        for (var run = 0; run < 4; run++)
        {
            await app.RunAsync();
            app.Clock.Advance(TimeSpan.FromMinutes(5));
        }

        Assert.Equal(1, app.Limits.Asked.Count(asked => asked == number));
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"), await app.StateAsync(tenantId, waiting));
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Queued"), await app.StateAsync(neighborId, neighbor));

        // A las 24 horas de aquellos envíos se liberan sus lugares: la difusión sigue sola, dentro de su plazo.
        app.Clock.Advance(TimeSpan.FromHours(4));
        await app.RunAsync();
        await app.DeliverAsync();
        await app.RunAsync();
        await app.DeliverAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent, Sent"), await app.StateAsync(tenantId, waiting));
        Assert.Equal(2, app.Limits.Asked.Count(asked => asked == number));
        Assert.Equal(6, app.Meta.Total);
    }

    [Fact]
    public async Task A_broadcast_whose_window_ended_is_paused_with_the_daily_limit_full_and_without_asking_meta()
    {
        await using var app = await QuotaHost.StartAsync(limit: 2);
        var (tenantId, number) = await app.OrganizationAsync();
        var open = await app.AddAsync(tenantId, contacts: 3);
        await app.RunAsync();
        await app.DeliverAsync();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var closing = await app.AddAsync(tenantId, contacts: 2, TimeSpan.FromMinutes(30));
        await app.RunAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"), await app.StateAsync(tenantId, closing));

        // El aviso de cierre se perdió y el cupo lo tiene lleno una difusión más vieja, que sigue esperando.
        app.Clock.Advance(TimeSpan.FromMinutes(30));
        await app.RunAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.WindowExpired, "Pending, Pending"),
            await app.StateAsync(tenantId, closing));
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Pending, Sent, Sent"), await app.StateAsync(tenantId, open));
        Assert.Equal([number], app.Limits.Asked);
        Assert.Equal(2, app.Meta.Total);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(1)]
    public async Task Shortening_the_validity_closes_the_broadcast_on_the_next_run_with_or_without_room(int limit)
    {
        await using var app = await QuotaHost.StartAsync(limit);
        var (tenantId, _) = await app.OrganizationAsync();
        await app.AddAsync(tenantId, contacts: 1);
        await app.RunAsync();
        await app.DeliverAsync();
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var broadcast = await app.AddAsync(tenantId, contacts: 2);

        app.Clock.Advance(TimeSpan.FromHours(3));
        app.Validity.Broadcasts = TimeSpan.FromHours(2);
        await app.RunAsync();
        await app.DeliverAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.WindowExpired, "Pending, Pending"),
            await app.StateAsync(tenantId, broadcast));
        Assert.Equal(1, app.Meta.Total);
    }

    [Theory]
    [InlineData(WhatsAppRecipientStatus.Unsubscribed, true, 1)]
    [InlineData(WhatsAppRecipientStatus.Failed, false, 1)]
    [InlineData(WhatsAppRecipientStatus.Uncertain, false, 1)]
    [InlineData(WhatsAppRecipientStatus.Sent, false, 1)]
    public async Task Only_what_meta_may_have_received_takes_a_place_in_the_daily_limit(WhatsAppRecipientStatus outcome, bool freesThePlace,
        int posts)
    {
        await using var app = await QuotaHost.StartAsync(limit: 1);
        var (tenantId, _) = await app.OrganizationAsync();
        var broadcast = await app.AddAsync(tenantId, contacts: 2);
        await app.RunAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Pending, Queued"), await app.StateAsync(tenantId, broadcast));

        var first = await app.QueuedRecipientAsync(tenantId, broadcast);
        if (outcome == WhatsAppRecipientStatus.Unsubscribed) await app.WithdrawConsentAsync(tenantId, first.CustomerId);
        if (outcome == WhatsAppRecipientStatus.Failed) app.Meta.Answers[first.WaId] = (HttpStatusCode.BadRequest, """{"error":{"code":131026}}""");
        if (outcome == WhatsAppRecipientStatus.Uncertain) app.Meta.Answers[first.WaId] = (HttpStatusCode.OK, "{}");
        await app.DeliverAsync();

        await app.RunAsync();
        await app.DeliverAsync();
        string[] expected = [outcome.ToString(), freesThePlace ? "Sent" : "Pending"];
        Assert.Equal((freesThePlace ? WhatsAppBroadcastStatus.Sent : WhatsAppBroadcastStatus.Sending, null, string.Join(", ", expected.Order())),
            await app.StateAsync(tenantId, broadcast));
        Assert.Equal(posts, app.Meta.Total);
    }

    /// <summary>
    /// Meta pausa la plantilla con la cola llena: lo encolado se frena antes de llamarla, así que no ocupa el límite. Otra difusión, con su
    /// plantilla aprobada, sale en la vuelta siguiente.
    /// </summary>
    [Fact]
    public async Task A_template_paused_with_the_queue_full_leaves_the_daily_limit_to_another_broadcast()
    {
        await using var app = await QuotaHost.StartAsync(limit: 2);
        var (tenantId, _) = await app.OrganizationAsync();
        var paused = await app.AddAsync(tenantId, contacts: 2);
        await app.RunAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Queued, Queued"), await app.StateAsync(tenantId, paused));
        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var other = await app.AddAsync(tenantId, contacts: 2);

        await app.PauseTemplateAsync(tenantId, paused);
        await app.DeliverAsync();
        Assert.Equal((0, "Failed, Failed"), (app.Meta.Total, (await app.StateAsync(tenantId, paused)).Recipients));
        await app.RunAsync();
        await app.DeliverAsync();

        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent, Sent"), await app.StateAsync(tenantId, other));
        Assert.Equal(2, app.Meta.Total);
    }

    [Theory]
    [InlineData(131048)]
    [InlineData(368)]
    [InlineData(131031)]
    public async Task A_day_in_which_meta_rejects_everything_burns_no_more_than_one_daily_limit(int error)
    {
        await using var app = await QuotaHost.StartAsync(limit: 2);
        var (tenantId, _) = await app.OrganizationAsync();
        var broadcast = await app.AddAsync(tenantId, contacts: 6);
        app.Meta.ToEveryone = (HttpStatusCode.BadRequest, $"{{\"error\":{{\"code\":{error}}}}}");

        // El 131048 es pasajero y la cola lo reintenta antes de darlo por fallido; los otros dos fallan en el momento.
        for (var hour = 0; hour < 23; hour++)
        {
            await app.RunAsync();
            await app.DeliverAsync();
            app.Clock.Advance(TimeSpan.FromHours(1));
        }

        Assert.Equal(2, app.Meta.People);
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Failed, Failed, Pending, Pending, Pending, Pending"),
            await app.StateAsync(tenantId, broadcast));
    }

    /// <summary>Una instalación aislada con su reloj, su tope de Meta y su Cloud API simulados. La vuelta y la cola corren a mano.</summary>
    private sealed class QuotaHost : IAsyncDisposable
    {
        private readonly ApiFactory _factory = new() { BackgroundJobs = false };
        private readonly WebApplicationFactory<Program> _host;

        private QuotaHost(int limit)
        {
            Limits = new CountedLimit(limit);
            _host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
                services.Replace(ServiceDescriptor.Singleton<IWhatsAppTemplateClient>(Limits));
                services.Replace(ServiceDescriptor.Singleton<IOutboxValidityPolicy>(Validity));
                services.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => Meta);
            }));
        }

        internal FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        internal FakeMeta Meta { get; } = new();
        internal CountedLimit Limits { get; }
        internal ChangingValidity Validity { get; } = new();

        internal static async Task<QuotaHost> StartAsync(int limit)
        {
            var app = new QuotaHost(limit);
            await app._factory.InitializeAsync();
            return app;
        }

        internal Task<(Guid TenantId, string PhoneNumberId)> OrganizationAsync() =>
            WhatsAppBroadcastPacingTests.SeedBroadcastScenarioAsync(_factory, coexistence: false, 0, 0, Clock.GetUtcNow().UtcDateTime);

        /// <summary>Una difusión inmediata a contactos nuevos que aceptan promociones, con las 24 horas de plazo o con uno más corto.</summary>
        internal async Task<Guid> AddAsync(Guid tenantId, int contacts, TimeSpan? window = null)
        {
            await using var scope = _host.Services.CreateAsyncScope();
            var nowUtc = Clock.GetUtcNow().UtcDateTime;
            return await WhatsAppBroadcastPacingTests.AddBroadcastAsync(scope.ServiceProvider, tenantId, contacts, nowUtc,
                sendUntilUtc: nowUtc + window);
        }

        internal Task RunAsync() => DispatchAsync(_host);

        internal Task DeliverAsync() => WhatsAppBroadcastTests.DeliverAsync(_host);

        internal Task<(WhatsAppBroadcastStatus Status, WhatsAppBroadcastPauseReason? Reason, string Recipients)> StateAsync(Guid tenantId, Guid broadcastId) =>
            BroadcastStateAsync(_host, tenantId, broadcastId);

        internal async Task<(Guid CustomerId, string WaId)> QueuedRecipientAsync(Guid tenantId, Guid broadcastId)
        {
            await using var scope = _host.Services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var row = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppBroadcastRecipient>().AsNoTracking()
                .SingleAsync(value => value.BroadcastId == broadcastId && value.Status == WhatsAppRecipientStatus.Queued, Ct);
            return (row.CustomerId, row.WaId);
        }

        internal Task WithdrawConsentAsync(Guid tenantId, Guid customerId) => ChangeAsync(tenantId, async (context, ct) =>
            (await context.Set<WhatsAppCustomer>().SingleAsync(value => value.Id == customerId, ct))
                .ChangeConsent(WhatsAppConsent.Declined, WhatsAppConsentSource.Manual, Clock.GetUtcNow().UtcDateTime));

        /// <summary>Meta avisa que pausó la plantilla de esa difusión.</summary>
        internal Task PauseTemplateAsync(Guid tenantId, Guid broadcastId) => ChangeAsync(tenantId, async (context, ct) =>
        {
            var template = await context.Set<WhatsAppTemplate>().SingleAsync(value => context.Set<WhatsAppBroadcast>()
                .Any(broadcast => broadcast.Id == broadcastId && broadcast.TemplateId == value.Id), ct);
            var state = await context.Set<WhatsAppTemplateState>().SingleAsync(value => value.MetaName == template.MetaName, ct);
            Assert.True(state.Apply(null, WhatsAppTemplateStatus.Paused, WhatsAppTemplateCategory.Marketing, null, Clock.GetUtcNow().UtcDateTime));
        });

        private async Task ChangeAsync(Guid tenantId, Func<ApplicationDbContext, CancellationToken, Task> change)
        {
            await using var scope = _host.Services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await change(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>(), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        public async ValueTask DisposeAsync()
        {
            await _host.DisposeAsync();
            await _factory.DisposeAsync();
        }
    }

    /// <summary>El tope de Meta de cada número, que anota cada vez que se lo preguntan.</summary>
    private sealed class CountedLimit(int limit) : IWhatsAppTemplateClient
    {
        internal ConcurrentQueue<string> Asked { get; } = new();

        public Task<Result<int?>> GetMessagingLimitAsync(string phoneNumberId, string token, CancellationToken ct)
        {
            Asked.Enqueue(phoneNumberId);
            return Task.FromResult(Result.Success<int?>(limit));
        }

        public Task<Result<WhatsAppMetaTemplate>> CreateAsync(string wabaId, string token, WhatsAppTemplateSubmission submission, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result> DeleteAsync(string wabaId, string token, string metaName, string metaTemplateId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result<IReadOnlyList<WhatsAppMetaTemplate>>> ListAsync(string wabaId, string token, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    /// <summary>La vigencia de Plataforma, que la prueba acorta con la difusión en curso.</summary>
    private sealed class ChangingValidity : IOutboxValidityPolicy
    {
        internal TimeSpan Broadcasts { get; set; } = TimeSpan.FromHours(24);

        public ValueTask<OutboxValidityPeriods> GetPeriodsAsync(CancellationToken cancellationToken) =>
            ValueTask.FromResult(OutboxValidityPeriods.Default with { Broadcasts = Broadcasts });
    }

    /// <summary>El estado guardado de la difusión y el de cada destinatario, en orden alfabético.</summary>
    private static async Task<(WhatsAppBroadcastStatus Status, WhatsAppBroadcastPauseReason? Reason, string Recipients)> BroadcastStateAsync(
        WebApplicationFactory<Program> host, Guid tenantId, Guid broadcastId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var broadcast = await db.Set<WhatsAppBroadcast>().AsNoTracking().SingleAsync(value => value.Id == broadcastId, Ct);
        var recipients = await db.Set<WhatsAppBroadcastRecipient>().AsNoTracking().Where(value => value.BroadcastId == broadcastId)
            .Select(value => value.Status).ToArrayAsync(Ct);
        return (broadcast.Status, broadcast.PausedReason, string.Join(", ", recipients.Select(value => value.ToString()).Order()));
    }
}
