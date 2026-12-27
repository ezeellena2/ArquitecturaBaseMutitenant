using System.Collections.Concurrent;
using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

// El tope diario de Meta, con reloj y base propios. Nadie recorre las difusiones: cada una sigue con el aviso que deja al esperar.
public sealed partial class WhatsAppBroadcastTests
{
    [Fact]
    public async Task What_did_not_fit_in_the_daily_limit_goes_out_when_places_free_up_asking_meta_once_an_hour()
    {
        await using var app = await QuotaHost.StartAsync(limit: 3);
        // La organización le escribió ayer a tres personas y hoy suma una difusión a otras dos. Su vecina tiene lugar.
        var (tenantId, number) = await app.OrganizationAsync();
        await app.AddAsync(tenantId, contacts: 3);
        await app.AdvanceAsync(TimeSpan.FromHours(20));
        app.Limits.Asked.Clear();
        var waiting = await app.AddAsync(tenantId, contacts: 2);
        var (neighborId, _) = await app.OrganizationAsync();
        var neighbor = await app.AddAsync(neighborId, contacts: 1);

        await app.AdvanceAsync(TimeSpan.FromMinutes(59));
        Assert.Equal(1, app.Limits.Asked.Count(asked => asked == number));
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"), await app.StateAsync(tenantId, waiting));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent"), await app.StateAsync(neighborId, neighbor));

        // Meta puede subir el tope sin avisar: se le vuelve a preguntar cada hora. A las 24 horas de aquellos envíos se liberan sus lugares y
        // la difusión sigue sola, dentro de su plazo.
        await app.AdvanceAsync(TimeSpan.FromHours(2.5));
        Assert.Equal(4, app.Limits.Asked.Count(asked => asked == number));
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"), await app.StateAsync(tenantId, waiting));
        await app.AdvanceAsync(TimeSpan.FromHours(1));
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent, Sent"), await app.StateAsync(tenantId, waiting));
        // La de la cuarta hora y la de cuando se liberó el lugar.
        Assert.Equal(6, app.Limits.Asked.Count(asked => asked == number));
        Assert.Equal(6, app.Meta.Total);
        app.AssertOnlyClosings();
    }

    [Fact]
    public async Task A_broadcast_whose_window_ended_is_paused_with_the_daily_limit_full_and_without_asking_meta()
    {
        await using var app = await QuotaHost.StartAsync(limit: 2);
        var (tenantId, number) = await app.OrganizationAsync();
        var open = await app.AddAsync(tenantId, contacts: 3);
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        var closing = await app.AddAsync(tenantId, contacts: 2, TimeSpan.FromMinutes(30));
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"), await app.StateAsync(tenantId, closing));

        // El aviso de cierre se pierde con la cola, y el cupo lo tiene lleno una difusión más vieja, que sigue esperando.
        app.Limits.Asked.Clear();
        app.Signals.Lose();
        app.Clock.Advance(TimeSpan.FromMinutes(30));
        await app.RecoverAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.WindowExpired, "Pending, Pending"),
            await app.StateAsync(tenantId, closing));
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Pending, Sent, Sent"), await app.StateAsync(tenantId, open));
        // Solo por la que sigue abierta.
        Assert.Equal([number], app.Limits.Asked);
        Assert.Equal(2, app.Meta.Total);
    }

    /// <summary>
    /// Plataforma acorta la vigencia con la difusión en curso: se cierra a la hora nueva y no a la que se programó al crearla, tenga lugar en
    /// el cupo o no. Si ya pasó, en el momento. A la que está en pausa nadie la mira mientras tanto: solo la cierra su aviso.
    /// </summary>
    [Theory]
    [InlineData(10, 2, false)]
    [InlineData(1, 2, false)]
    [InlineData(1, 4, false)]
    [InlineData(10, 4, true)]
    public async Task Shortening_the_validity_moves_the_close_of_the_open_broadcasts(int limit, int hours, bool paused)
    {
        await using var app = await QuotaHost.StartAsync(limit);
        var (tenantId, _) = await app.OrganizationAsync();
        await app.AddAsync(tenantId, contacts: 1);
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        app.HoldLimit = true;
        var broadcast = await app.AddAsync(tenantId, contacts: 2);
        await app.AdvanceAsync(TimeSpan.FromHours(3));
        Assert.Equal((WhatsAppBroadcastStatus.Scheduled, null, "Pending, Pending"), await app.StateAsync(tenantId, broadcast));
        if (paused) await PauseAsync(app.Host, tenantId, broadcast);
        var open = await app.StateAsync(tenantId, broadcast);

        await app.ShortenValidityAsync(TimeSpan.FromHours(hours));
        await app.AdvanceAsync(TimeSpan.Zero);
        if (hours > 3)
        {
            Assert.Equal(open, await app.StateAsync(tenantId, broadcast));
            await app.AdvanceAsync(TimeSpan.FromHours(hours - 3) + TimeSpan.FromSeconds(5));
        }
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
        await app.SignalsAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Pending, Queued"), await app.StateAsync(tenantId, broadcast));

        var first = await app.QueuedRecipientAsync(tenantId, broadcast);
        if (outcome == WhatsAppRecipientStatus.Unsubscribed) await app.WithdrawConsentAsync(tenantId, first.CustomerId);
        if (outcome == WhatsAppRecipientStatus.Failed) app.Meta.Answers[first.WaId] = (HttpStatusCode.BadRequest, """{"error":{"code":131026}}""");
        if (outcome == WhatsAppRecipientStatus.Uncertain) app.Meta.Answers[first.WaId] = (HttpStatusCode.OK, "{}");
        await app.DeliverAsync();

        // Quien devuelve su lugar avisa: el siguiente entra enseguida, sin esperar a mañana.
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));
        string[] expected = [outcome.ToString(), freesThePlace ? "Sent" : "Pending"];
        Assert.Equal((freesThePlace ? WhatsAppBroadcastStatus.Sent : WhatsAppBroadcastStatus.Sending, null, string.Join(", ", expected.Order())),
            await app.StateAsync(tenantId, broadcast));
        Assert.Equal(posts, app.Meta.Total);
    }

    /// <summary>
    /// Meta pausa la plantilla con la cola llena: lo encolado se frena antes de llamarla, así que no ocupa el límite. Otra difusión, con su
    /// plantilla aprobada, sale en cuanto se liberan los lugares.
    /// </summary>
    [Fact]
    public async Task A_template_paused_with_the_queue_full_leaves_the_daily_limit_to_another_broadcast()
    {
        await using var app = await QuotaHost.StartAsync(limit: 2);
        var (tenantId, _) = await app.OrganizationAsync();
        var paused = await app.AddAsync(tenantId, contacts: 2);
        await app.SignalsAsync();
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Queued, Queued"), await app.StateAsync(tenantId, paused));
        app.Clock.Advance(TimeSpan.FromSeconds(1));
        var other = await app.AddAsync(tenantId, contacts: 2);
        await app.SignalsAsync();

        await app.PauseTemplateAsync(tenantId, paused);
        await app.DeliverAsync();
        Assert.Equal((0, "Failed, Failed"), (app.Meta.Total, (await app.StateAsync(tenantId, paused)).Recipients));
        // Los dos que dejaron su lugar piden lo mismo: alcanza con un aviso.
        Assert.Single(app.Signals.Pending, signal => signal.Message is CheckWhatsAppBroadcasts && signal.DueAt < app.Clock.GetUtcNow().AddMinutes(1));
        await app.AdvanceAsync(TimeSpan.FromMinutes(1));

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
        for (var hour = 0; hour < 23; hour++) await app.AdvanceAsync(TimeSpan.FromHours(1));

        Assert.Equal(2, app.Meta.People);
        Assert.Equal((WhatsAppBroadcastStatus.Sending, null, "Failed, Failed, Pending, Pending, Pending, Pending"),
            await app.StateAsync(tenantId, broadcast));
    }

    /// <summary>
    /// Una instalación aislada con su reloj, su tope de Meta y su Cloud API simulados. Los avisos los entrega la prueba a su hora, y después de
    /// cada uno corre la cola de salida.
    /// </summary>
    private sealed class QuotaHost : IAsyncDisposable
    {
        private readonly ApiFactory _factory = new() { BackgroundJobs = false };
        private readonly WebApplicationFactory<Program> _host;

        private QuotaHost(Func<int> limit, Action<IWebHostBuilder>? configure)
        {
            Limits = new CountedLimit(() => HoldLimit ? 0 : limit());
            _host = _factory.WithWebHostBuilder(builder =>
            {
                SignalQueue.Install(builder, TimeSpan.Zero, BroadcastSignals);
                builder.ConfigureTestServices(services =>
                {
                    services.Replace(ServiceDescriptor.Singleton<TimeProvider>(Clock));
                    services.Replace(ServiceDescriptor.Singleton<IWhatsAppTemplateClient>(Limits));
                    services.Replace(ServiceDescriptor.Singleton<IOutboxValidityPolicy>(Validity));
                    services.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => Meta);
                });
                configure?.Invoke(builder);
            });
        }

        internal WebApplicationFactory<Program> Host => _host;

        internal SignalQueue Signals => SignalQueue.Of(_host);

        /// <summary>Meta no le deja lugar a nadie, sea cual sea el tope.</summary>
        internal bool HoldLimit { get; set; }

        internal FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        internal FakeMeta Meta { get; } = new();
        internal CountedLimit Limits { get; }
        internal ChangingValidity Validity { get; } = new();

        /// <summary>Cuántas copias atienden cada aviso a la vez, como si el transporte lo entregara repetido.</summary>
        internal int Copies { get; set; } = 1;

        internal static Task<QuotaHost> StartAsync(int limit) => StartAsync(() => limit);

        internal static async Task<QuotaHost> StartAsync(Func<int> limit, Action<IWebHostBuilder>? configure = null)
        {
            var app = new QuotaHost(limit, configure);
            await app._factory.InitializeAsync();
            return app;
        }

        internal Task<(Guid TenantId, string PhoneNumberId)> OrganizationAsync() =>
            WhatsAppBroadcastPacingTests.SeedBroadcastScenarioAsync(_factory, coexistence: false, 0, 0, Clock.GetUtcNow().UtcDateTime);

        /// <summary>Una difusión inmediata a contactos nuevos que aceptan promociones, con las 24 horas de plazo o con uno más corto.</summary>
        internal async Task<Guid> AddAsync(Guid tenantId, int contacts, TimeSpan? window = null, TimeSpan startsIn = default)
        {
            await using var scope = _host.Services.CreateAsyncScope();
            var nowUtc = Clock.GetUtcNow().UtcDateTime;
            return await WhatsAppBroadcastPacingTests.AddBroadcastAsync(scope.ServiceProvider, tenantId, contacts, nowUtc,
                sendUntilUtc: nowUtc + startsIn + window, notify: true, startsIn: startsIn, validity: Validity.Broadcasts);
        }

        /// <summary>La cuenta de Meta de ese número.</summary>
        internal static Task<string> AccountAsync(IServiceProvider services, string phoneNumberId) =>
            services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>().AsNoTracking()
                .Where(channel => channel.PhoneNumberId == phoneNumberId).Select(channel => channel.WabaId).SingleAsync(Ct);

        /// <summary>Lo que llega de Meta o hace Plataforma, sin entrar en ninguna organización.</summary>
        internal async Task OnPlatformAsync(Func<IServiceProvider, CancellationToken, Task> change)
        {
            await using var scope = _host.Services.CreateAsyncScope();
            Assert.True((await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await change(scope.ServiceProvider, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct)).IsSuccess);
        }

        internal Task ChangeOrganizationAsync(Guid tenantId, Func<Tenant, Result> change) => OnPlatformAsync(async (services, ct) =>
            Assert.True(change((await services.GetRequiredService<ITenantRepository>().GetByIdAsync(tenantId, ct))!).IsSuccess));

        /// <summary>Alguien de la organización toca «Cancelar difusión».</summary>
        internal Task CancelAsync(Guid tenantId, Guid broadcastId) => AsPersonAsync(tenantId, async (services, ct) =>
        {
            var version = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppBroadcast>().AsNoTracking()
                .Where(value => value.Id == broadcastId).Select(value => value.Version).SingleAsync(ct);
            return (await services.GetRequiredService<IWhatsAppBroadcastService>()
                .CancelAsync(broadcastId, new CancelWhatsAppBroadcastRequest(version), ct)).IsSuccess;
        });

        /// <summary>Lo que hace alguien de la organización, por el servicio de su pantalla.</summary>
        internal async Task AsPersonAsync(Guid tenantId, Func<IServiceProvider, CancellationToken, Task<bool>> change)
        {
            await using var scope = _host.Services.CreateAsyncScope();
            using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            Assert.True(await change(scope.ServiceProvider, Ct));
        }

        /// <summary>Entrega los avisos que vencieron, sin correr la cola de salida.</summary>
        internal Task SignalsAsync() => DispatchAsync(_host);

        internal Task DeliverAsync() => WhatsAppBroadcastTests.DeliverAsync(_host);

        /// <summary>Pasa el tiempo: cada aviso se entrega a su hora, y lo que deja en la cola sale.</summary>
        internal async Task AdvanceAsync(TimeSpan by)
        {
            Signals.Copies = Copies;
            await SignalsAsync();
            await DeliverAsync();
            await Signals.AdvanceAsync(_host, Clock, by, Ct, DeliverAsync);
            await DeliverAsync();
        }

        /// <summary>
        /// La revisión que vale para la organización: la de su marca. Una que quedó reemplazada por otra más temprana llega a su hora y no hace nada.
        /// </summary>
        internal async Task<SignalQueue.Signal> ReviewAsync(Guid tenantId)
        {
            await using var admin = NpgsqlDataSource.Create(_factory.AdminConnectionString);
            await using var mark = admin.CreateCommand(
                "SELECT turn_id FROM dispatch.turn_reservations WHERE contract = 'whatsapp.check-broadcasts' AND tenant_key = $1");
            mark.Parameters.AddWithValue(tenantId);
            var turnId = Assert.IsType<Guid>(await mark.ExecuteScalarAsync(Ct));
            return Assert.Single(Signals.Pending, signal => signal.Message is CheckWhatsAppBroadcasts check && check.TurnId == turnId);
        }

        /// <summary>Arranca una copia: retoma todo lo que quedó sin aviso.</summary>
        internal async Task RecoverAsync()
        {
            await using (var scope = _host.Services.CreateAsyncScope())
                Assert.True((await scope.ServiceProvider.GetRequiredService<IWhatsAppBroadcastTriggerService>().RequestRecoveryAsync(Ct)).IsSuccess);
            await AdvanceAsync(TimeSpan.Zero);
        }

        /// <summary>Plataforma guarda una vigencia más corta y lo avisa en la misma transacción.</summary>
        internal async Task ShortenValidityAsync(TimeSpan broadcasts)
        {
            Validity.Broadcasts = broadcasts;
            await using var scope = _host.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                foreach (var observer in scope.ServiceProvider.GetServices<IOutboxValidityObserver>())
                    await observer.OnValidityShortenedAsync(OutboxValidityCategory.Broadcasts, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        /// <summary>No quedó nadie esperando: solo los cierres, que llegan a su hora y no encuentran nada.</summary>
        internal void AssertOnlyClosings() =>
            Assert.All(Signals.Pending, signal => Assert.True(signal.Message is TriggerWhatsAppBroadcast { Closing: true }, signal.Message.ToString()));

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

        /// <summary>Meta avisa que rechazó la plantilla de esa difusión.</summary>
        internal async Task RejectTemplateAsync(Guid tenantId, string number, Guid broadcastId)
        {
            var name = string.Empty;
            await AsPersonAsync(tenantId, async (services, ct) =>
            {
                var context = services.GetRequiredService<ApplicationDbContext>();
                name = await context.Set<WhatsAppTemplate>().AsNoTracking().Where(value => context.Set<WhatsAppBroadcast>()
                    .Any(broadcast => broadcast.Id == broadcastId && broadcast.TemplateId == value.Id)).Select(value => value.MetaName).SingleAsync(ct);
                return true;
            });
            await OnPlatformAsync(async (services, ct) =>
            {
                var account = await AccountAsync(services, number);
                var state = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppTemplateState>().AsNoTracking()
                    .SingleAsync(value => value.WabaId == account && value.MetaName == name, ct);
                await services.GetRequiredService<WhatsAppTemplateStateWriter>().ApplyAsync(account, [new WhatsAppMetaTemplate(state.MetaTemplateId,
                    state.MetaName, state.MetaLanguage, WhatsAppTemplateStatus.Rejected, null, "ABUSIVE_CONTENT")
                { OccurredAtUtc = Clock.GetUtcNow().UtcDateTime }], null, ct);
            });
        }

        /// <summary>Lo que otra copia le hace a la cola de salida de la organización sin que nadie se entere: tomar sus mensajes o darlos por salidos.</summary>
        internal Task OnQueueAsync(Guid tenantId, Action<OutboxMessage> change) => ChangeAsync(tenantId, async (context, ct) =>
        {
            var messages = await context.OutboxMessages.Where(message => message.TenantId == tenantId).OrderBy(message => message.Id).ToArrayAsync(ct);
            Assert.NotEmpty(messages);
            Array.ForEach(messages, change);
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
    private sealed class CountedLimit(Func<int?> limit) : IWhatsAppTemplateClient
    {
        internal ConcurrentQueue<string> Asked { get; } = new();

        /// <summary>Lo que contesta en lugar del tope.</summary>
        internal Error? Failure { get; set; }

        /// <summary>Lo que pasa, una vez, mientras Meta contesta.</summary>
        internal Func<Task>? Meanwhile;

        /// <summary>Lo que tarda cada respuesta.</summary>
        internal Action? Takes { get; set; }

        public async Task<Result<int?>> GetMessagingLimitAsync(string phoneNumberId, string token, CancellationToken ct)
        {
            Asked.Enqueue(phoneNumberId);
            Takes?.Invoke();
            if (Interlocked.Exchange(ref Meanwhile, null) is { } change) await change();
            return Failure is { } failure ? Result.Failure<int?>(failure) : Result.Success(limit());
        }

        public Task<Result<WhatsAppMetaTemplate>> CreateAsync(string wabaId, string token, WhatsAppTemplateSubmission submission, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<Result> DeleteAsync(string wabaId, string token, string metaName, string metaTemplateId, CancellationToken ct) =>
            Task.FromResult(Result.Success());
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
