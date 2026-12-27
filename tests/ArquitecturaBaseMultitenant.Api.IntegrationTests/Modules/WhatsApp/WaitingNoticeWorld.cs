using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Un host con la cola de «Chats esperando» y el reloj en manos de la prueba: guarda cada señal con la hora en que vence y la entrega
/// por su consumidor cuando llega, como el transporte. La recuperación del arranque solo corre cuando la pide la prueba.
/// </summary>
internal sealed class WaitingNoticeWorld : IMessageQueue, IAsyncDisposable
{
    /// <summary>Alcanza para recuperar 50 organizaciones y entregar sus primeros vencimientos. Corta una señal que vuelve sin parar.</summary>
    private const int MaxDeliveries = 64;

    private readonly ApiFactory _factory;
    private readonly WebApplicationFactory<Program> _origin;
    private readonly ShiftedClock _clock;
    private readonly Lock _gate = new();
    private readonly List<Signal> _pending = [];
    private int _delivered;

    public WaitingNoticeWorld(ApiFactory factory, WebApplicationFactory<Program>? origin = null, Action<IWebHostBuilder>? configure = null,
        TimeProvider? clock = null)
    {
        _factory = factory;
        _clock = new ShiftedClock(clock ?? TimeProvider.System);
        _origin = origin ?? WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        Host = _origin.WithWebHostBuilder(builder =>
        {
            configure?.Invoke(builder);
            // Acá los mensajes quedan en memoria: si esta copia consumiera de RabbitMQ, se quedaría con la señal de una que sí lo usa.
            builder.UseSetting("FileDispatch:Enabled", "false");
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<IMessageQueue>(this));
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(_clock));
            });
        });
    }

    internal sealed record Signal(IQueuedMessage Message, DateTimeOffset DueAt, TimeSpan Delay);

    public WebApplicationFactory<Program> Host { get; }

    public DateTimeOffset Now => _clock.GetUtcNow();

    /// <summary>Desde acá el tiempo pasa solo con <see cref="AdvanceAsync"/>: con la PC cargada, unos segundos de margen no se gastan.</summary>
    public void FreezeClock() => _clock.Freeze();

    /// <summary>Las que todavía no se entregaron, la que vence antes primero.</summary>
    public IReadOnlyList<Signal> Pending
    {
        get { lock (_gate) return [.. _pending.OrderBy(signal => signal.DueAt)]; }
    }

    public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken) where TMessage : class, IQueuedMessage =>
        SendAsync(message, TimeSpan.Zero, cancellationToken);

    public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
        where TMessage : class, IQueuedMessage
    {
        if (message is CheckWhatsAppWaitingNotices or RecheckWhatsAppWaitingNotices)
            lock (_gate) _pending.Add(new(message, Now + delay, delay));
        return Task.CompletedTask;
    }

    public void LoseQueue()
    {
        lock (_gate) _pending.Clear();
    }

    public void LoseImmediateSignals()
    {
        lock (_gate) _pending.RemoveAll(signal => signal.DueAt <= Now);
    }

    /// <summary>Entrega en orden las que ya vencieron, con las que esas dejen. Las consume este host o la <paramref name="copy"/> que se pida.</summary>
    public async Task DeliverAsync(CancellationToken ct, WebApplicationFactory<Program>? copy = null)
    {
        while (TakeDue() is { } signal) await ConsumeAsync(copy ?? Host, signal.Message, ct);
    }

    /// <summary>Pasa el tiempo: cada señal se entrega a su hora.</summary>
    public async Task AdvanceAsync(TimeSpan by, CancellationToken ct, WebApplicationFactory<Program>? copy = null)
    {
        var until = Now + by;
        while (Pending is [var next, ..] && next.DueAt <= until)
        {
            _clock.MoveTo(next.DueAt);
            await DeliverAsync(ct, copy);
        }
        _clock.MoveTo(until);
    }

    /// <summary>Como el transporte: el mensaje vuelve de su JSON y se consume en el alcance de su organización, o sin alcance en Plataforma.</summary>
    public static Task ConsumeAsync(WebApplicationFactory<Program> host, IQueuedMessage message, CancellationToken ct) =>
        message switch
        {
            CheckWhatsAppWaitingNotices check => DeliverToConsumerAsync(host, check, ct),
            RecheckWhatsAppWaitingNotices recheck => DeliverToConsumerAsync(host, recheck, ct),
            _ => throw new ArgumentException("Unknown waiting notice signal.", nameof(message)),
        };

    private static async Task DeliverToConsumerAsync<TMessage>(WebApplicationFactory<Program> host, TMessage message, CancellationToken ct)
        where TMessage : class, IQueuedMessage
    {
        var received = JsonSerializer.Deserialize<TMessage>(JsonSerializer.Serialize(message))!;
        await using var scope = host.Services.CreateAsyncScope();
        using var organization = received.TenantId is { } tenantId
            ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId) : null;
        var result = await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<TMessage>>()
            .ConsumeAsync(received, ct);
        Assert.True(result.IsSuccess);
    }

    private Signal? TakeDue()
    {
        lock (_gate)
        {
            if (_pending.OrderBy(signal => signal.DueAt).FirstOrDefault() is not { } next || next.DueAt > Now) return null;
            Assert.True(++_delivered <= MaxDeliveries, "The waiting notice signals keep coming back.");
            _pending.Remove(next);
            return next;
        }
    }

    /// <summary>Una organización con WhatsApp, su número y su Dueño, que atiende.</summary>
    public async Task<Desk> OrganizationAsync(CancellationToken ct)
    {
        var client = WhatsAppAttentionJourney.Client(Host);
        var (owner, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(_factory, Host, client, ct);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(client, number, ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        return new Desk(this, client, WhatsAppAttentionJourney.Client(Host), owner, tenantId, number, await MemberIdAsync(tenantId, owner.UserId, ct));
    }

    /// <summary>Las consultas de Plataforma, con un operador que las atiende. Es una sola para toda la base.</summary>
    public async Task<Desk> PlatformAsync(CancellationToken ct)
    {
        var client = WhatsAppAttentionJourney.Client(Host);
        var account = await AccountJourney.RegisterAsync(Host, client, ct);
        await PlatformOperators.GrantAsync(Host.Services, account.UserId, [PlatformPermissions.WhatsApp.Manage, PlatformPermissions.WhatsApp.Attend], ct);
        await AccountJourney.AuthorizeAsync(client, "platform", ct);
        var platformNumber = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.PostAsync(client, "/api/platform/whatsapp/number",
            new { code = "signup-platform", phoneNumberId = platformNumber, wabaId = "waba-platform-" + platformNumber, coexistence = false }, ct);
        Assert.True(connected.StatusCode == HttpStatusCode.Created, await connected.Content.ReadAsStringAsync(ct));
        var number = (await WhatsAppAttentionJourney.JsonAsync(connected, ct)).GetProperty("number");
        using (var enabled = await client.PutAsJsonAsync("/api/platform/whatsapp/number",
            new { consultationsEnabled = true, version = number.GetProperty("version").GetUInt32() }, ct))
            Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        return new Desk(this, client, WhatsAppAttentionJourney.Client(Host), account, null, platformNumber, account.UserId);
    }

    public async Task<Guid> MemberIdAsync(Guid tenantId, Guid userId, CancellationToken ct)
    {
        await using var scope = Host.Services.CreateAsyncScope();
        using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Members.AsNoTracking()
            .Where(member => member.TenantId == tenantId && member.UserId == userId).Select(member => member.Id).SingleAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        await Host.DisposeAsync();
        await _origin.DisposeAsync();
    }

    internal sealed record Team(Guid Id, string Name);

    /// <summary>La bandeja de Clientes de una organización o la de Plataforma, con quien la atiende.</summary>
    internal sealed class Desk(WaitingNoticeWorld world, HttpClient attendant, HttpClient visitor, AccountJourney account, Guid? tenantId,
        string number, Guid memberId)
    {
        public HttpClient Client => attendant;
        public HttpClient Visitor => visitor;
        public AccountJourney Account => account;
        public Guid TenantId => tenantId!.Value;
        public string Number => number;
        public string Conversations => (tenantId is null ? "/api/platform/whatsapp" : "/api/organization/whatsapp/customers") + "/conversations";
        private string Teams => tenantId is null ? "/api/platform/whatsapp/teams" : "/api/organization/whatsapp/teams";

        /// <summary>Vuelve a entrar: con el reloj adelantado, el acceso de antes ya venció.</summary>
        public Task SignInAsync(CancellationToken ct) =>
            AccountJourney.AuthorizeAsync(attendant, tenantId is null ? "platform" : "business", ct, tenantId);

        /// <summary>Un equipo que avisa a los <paramref name="notifyAfterMinutes"/> minutos, con quien atiende o con esos integrantes.</summary>
        public async Task<Team> TeamAsync(int? notifyAfterMinutes, CancellationToken ct, params Guid[] members)
        {
            var name = "Ventas " + Guid.NewGuid().ToString("N")[..6];
            Guid[] memberIds = members.Length == 0 ? [memberId] : members;
            using var created = await WhatsAppAttentionJourney.PostAsync(attendant, Teams, tenantId is null
                ? new { name, memberIds, notifyAfterMinutes } : (object)new { name, inbox = "Customers", memberIds, notifyAfterMinutes }, ct);
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            return new Team((await WhatsAppAttentionJourney.JsonAsync(created, ct)).GetProperty("id").GetGuid(), name);
        }

        public async Task SaveTeamAsync(Team team, int? notifyAfterMinutes, CancellationToken ct, params Guid[] members)
        {
            using var current = await attendant.GetAsync($"{Teams}/{team.Id}", ct);
            Assert.Equal(HttpStatusCode.OK, current.StatusCode);
            var version = (await WhatsAppAttentionJourney.JsonAsync(current, ct)).GetProperty("version").GetUInt32();
            using var saved = await attendant.PutAsJsonAsync($"{Teams}/{team.Id}", new
            {
                name = team.Name,
                memberIds = members.Length == 0 ? [memberId] : members,
                notifyAfterMinutes,
                version,
            }, ct);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }

        /// <summary>Alguien escribió hace <paramref name="minutesAgo"/> minutos; devuelve su chat.</summary>
        public async Task<Guid> ReceiveAsync(int minutesAgo, CancellationToken ct, string? phone = null, string text = "Consulta")
        {
            var from = phone ?? WhatsAppAttentionJourney.NewPhone();
            await WhatsAppAttentionJourney.ReceiveAsync(world.Host, visitor, number, from, text, ct, world.Now.AddMinutes(-minutesAgo));
            return await ReadAsync(db => tenantId is null
                ? db.Set<PlatformWhatsAppChat>().Where(chat => chat.WaId == from).Select(chat => chat.Id).SingleAsync(ct)
                : db.Set<WhatsAppChat>().Where(chat => chat.WaId == from).Select(chat => chat.Id).SingleAsync(ct));
        }

        /// <summary>Un chat nuevo que espera en el equipo desde hace <paramref name="minutesAgo"/> minutos.</summary>
        public async Task<Guid> WaitAsync(Team team, int minutesAgo, CancellationToken ct)
        {
            var chatId = await ReceiveAsync(minutesAgo, ct);
            await TransferAsync(chatId, ct, teamId: team.Id);
            return chatId;
        }

        /// <summary>
        /// Un chat que atiende el Asistente ya encaminado al equipo por el bot, esperando desde hace <paramref name="minutesAgo"/>
        /// minutos sin pasarlo a atención manual.
        /// </summary>
        public async Task<Guid> RouteToTeamAsync(Team team, int minutesAgo, CancellationToken ct)
        {
            var chatId = await ReceiveAsync(minutesAgo, ct);
            await using var scope = world.Host.Services.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var organization = services.GetRequiredService<ITenantScope>().Enter(TenantId);
            Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async innerCt =>
            {
                var chat = await services.GetRequiredService<IWhatsAppChatRepository>().GetByIdForUpdateAsync(chatId, innerCt);
                Assert.NotNull(chat);
                chat.RouteToTeam(team.Id);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct)).IsSuccess);
            return chatId;
        }

        public async Task TransferAsync(Guid chatId, CancellationToken ct, Guid? teamId = null, Guid? memberId = null)
        {
            using var transferred = await WhatsAppAttentionJourney.PostAsync(attendant, $"{Conversations}/{chatId}/transfer",
                new { teamId, memberId, version = await VersionAsync(chatId, ct) }, ct);
            Assert.True(transferred.StatusCode == HttpStatusCode.OK, await transferred.Content.ReadAsStringAsync(ct));
        }

        public async Task<HttpStatusCode> TakeAsync(Guid chatId, CancellationToken ct)
        {
            using var taken = await attendant.PostAsync($"{Conversations}/{chatId}/take", null, ct);
            Assert.True(taken.StatusCode == HttpStatusCode.OK, await taken.Content.ReadAsStringAsync(ct));
            return taken.StatusCode;
        }

        public async Task ReplyAsync(Guid chatId, CancellationToken ct)
        {
            using var sent = await WhatsAppAttentionJourney.PostAsync(attendant, $"{Conversations}/{chatId}/messages", new { text = "Te respondo" }, ct);
            Assert.True(sent.StatusCode == HttpStatusCode.Created, await sent.Content.ReadAsStringAsync(ct));
        }

        public async Task<uint> VersionAsync(Guid chatId, CancellationToken ct)
        {
            using var detail = await attendant.GetAsync($"{Conversations}/{chatId}", ct);
            Assert.True(detail.StatusCode == HttpStatusCode.OK, await detail.Content.ReadAsStringAsync(ct));
            return (await WhatsAppAttentionJourney.JsonAsync(detail, ct)).GetProperty("conversation").GetProperty("version").GetUInt32();
        }

        /// <summary>Si el equipo ya avisó en este período.</summary>
        public Task<bool> IsMarkedAsync(Team team, CancellationToken ct) => ReadAsync(db => tenantId is null
            ? db.Set<PlatformWhatsAppTeamNotice>().AnyAsync(notice => notice.TeamId == team.Id, ct)
            : db.Set<WhatsAppTeamNotice>().AnyAsync(notice => notice.TeamId == team.Id, ct));

        /// <summary>Lee la base en el alcance de la bandeja.</summary>
        public async Task<T> ReadAsync<T>(Func<ApplicationDbContext, Task<T>> read)
        {
            await using var scope = world.Host.Services.CreateAsyncScope();
            using var organization = tenantId is { } organizationId
                ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organizationId) : null;
            return await read(scope.ServiceProvider.GetRequiredService<ApplicationDbContext>());
        }

        /// <summary>Los avisos encolados para quien atiende. Los que cifró otro host no se pueden leer y no son de esta prueba.</summary>
        public async Task<IReadOnlyList<EmailMessage>> EmailsAsync(CancellationToken ct)
        {
            await using var scope = world.Host.Services.CreateAsyncScope();
            var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
            var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
                .Where(value => value.Channel == "email").OrderBy(value => value.CreatedAtUtc).Select(value => value.EncryptedPayload).ToArrayAsync(ct);
            var messages = new List<EmailMessage>();
            foreach (var row in rows)
            {
                try { messages.Add(JsonSerializer.Deserialize<EmailMessage>(protector.Unprotect(row))!); }
                catch (System.Security.Cryptography.CryptographicException) { }
                catch (JsonException) { }
            }
            return [.. messages.Where(message => message.To == account.Email.Value && message.Subject.Contains("esperando", StringComparison.Ordinal))];
        }
    }

    /// <summary>La hora real corrida hacia adelante, porque los demás relojes del host siguen andando; congelada, la que dejó la prueba.</summary>
    private sealed class ShiftedClock(TimeProvider clock) : TimeProvider
    {
        private readonly Lock _gate = new();
        private TimeSpan _shift;
        private DateTimeOffset? _frozen;

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate) return _frozen ?? clock.GetUtcNow() + _shift;
        }

        public void Freeze()
        {
            lock (_gate) _frozen ??= clock.GetUtcNow() + _shift;
        }

        public void MoveTo(DateTimeOffset instant)
        {
            lock (_gate)
            {
                if (_frozen is { } stopped)
                {
                    if (instant > stopped) _frozen = instant;
                    return;
                }

                var ahead = instant - (clock.GetUtcNow() + _shift);
                if (ahead > TimeSpan.Zero) _shift += ahead;
            }
        }
    }
}
