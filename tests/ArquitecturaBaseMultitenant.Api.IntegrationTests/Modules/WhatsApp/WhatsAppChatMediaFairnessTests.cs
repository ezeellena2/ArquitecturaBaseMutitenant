using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// ADR 0080 (KAN-669): las descargas de los archivos del chat se reparten por organización. Acme recibe 600 archivos y Bosque
/// uno, con Meta lento: en la cola hay un solo turno de cada una, el de Acme baja un tramo de 5 y vuelve al final, y el de
/// Bosque termina antes que el último de Acme. Un turno que no es el vigente termina sin trabajar, un fallo queda anotado en la
/// fila, el rescate no le suma otra cadena a la organización que ya tiene una y vuelve a encolar el turno que se perdió.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppChatMediaFairnessTests(ApiFactory factory)
{
    private const int AcmeFiles = 600;
    private const int FilesPerWebhook = 50;
    private const string MediaId = "555000111";
    private static readonly byte[] Bytes = "Foto del pedido\n"u8.ToArray();
    private static readonly byte[] Digest = SHA256.HashData(Bytes);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Six_hundred_files_of_one_organization_do_not_hold_back_the_file_of_another()
    {
        using var transport = new SlowMetaMedia(TimeSpan.FromMilliseconds(20));
        await using var configured = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        await using var host = configured.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient<IWhatsAppMediaClient, WhatsAppMediaClient>().ConfigurePrimaryHttpMessageHandler(() => transport)));
        using var acmeOwner = WhatsAppAttentionJourney.Client(host);
        using var bosqueOwner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, acme) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, acmeOwner, Ct);
        var (_, bosque) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, bosqueOwner, Ct);
        var acmePhone = await ConnectAsync(acmeOwner);
        var bosquePhone = await ConnectAsync(bosqueOwner);
        var clock = host.Services.GetRequiredService<TimeProvider>();

        // Llegan las 600 de Acme y, después, la de Bosque.
        var acmeCustomer = WhatsAppAttentionJourney.NewPhone();
        for (var sent = 0; sent < AcmeFiles; sent += FilesPerWebhook)
            await ReceiveAsync(host, anonymous, clock, acmePhone, acmeCustomer, FilesPerWebhook);
        await ReceiveAsync(host, anonymous, clock, bosquePhone, WhatsAppAttentionJourney.NewPhone(), 1);
        Assert.Equal(AcmeFiles, await CountAsync(host, acme, WhatsAppChatFileLinkState.Pending));
        Assert.Equal(1, await CountAsync(host, bosque, WhatsAppChatFileLinkState.Pending));

        // Una ráfaga de 600 deja 600 filas y un solo turno.
        Assert.Equal(1, await TurnsAsync(host, acme));
        Assert.Equal(1, await TurnsAsync(host, bosque));

        // La cola los atiende en orden: el turno de Acme baja un tramo de 5 y vuelve al final, detrás del de Bosque.
        Assert.True((await ChatMediaTurns.RunQueuedAsync(host, acme, Ct)).IsSuccess);
        Assert.Equal(5, await CountAsync(host, acme, WhatsAppChatFileLinkState.Stored));
        Assert.Equal(1, await TurnsAsync(host, acme));
        Assert.True((await ChatMediaTurns.RunQueuedAsync(host, bosque, Ct)).IsSuccess);
        Assert.Equal(1, await CountAsync(host, bosque, WhatsAppChatFileLinkState.Stored));
        Assert.Equal(0, await TurnsAsync(host, bosque));
        Assert.Equal(AcmeFiles - 5, await CountAsync(host, acme, WhatsAppChatFileLinkState.Pending));

        // El turno vigente, con el lugar de Acme tomado por otra copia, termina sin trabajar ni volver a encolar, y suelta su
        // marca: la cadena la sigue quien tiene el lugar, o el rescate.
        var requests = transport.Requests;
        await using (var slot = await host.Services.GetRequiredService<IExclusiveSlots>().TryTakeAsync("turn:whatsapp:whatsapp.download-chat-media", acme, Ct))
        {
            Assert.NotNull(slot);
            Assert.True((await ChatMediaTurns.RunQueuedAsync(host, acme, Ct)).IsSuccess);
        }

        Assert.Equal(requests, transport.Requests);
        Assert.Equal(5, await CountAsync(host, acme, WhatsAppChatFileLinkState.Stored));
        Assert.Equal(0, await TurnsAsync(host, acme));

        // Meta no responde: cada archivo del tramo anota su intento en la fila y el turno sigue, sin fallar.
        transport.Unavailable = true;
        var beforeRetry = clock.GetUtcNow().UtcDateTime;
        Assert.True((await ChatMediaTurns.RunQueuedAsync(host, acme, Ct)).IsSuccess);
        var retried = await InTenantAsync(host, acme, sp => Db(sp).Set<WhatsAppChatFile>().AsNoTracking()
            .Where(file => file.State == WhatsAppChatFileLinkState.Retrying).ToArrayAsync(Ct));
        Assert.Equal(5, retried.Length);
        Assert.All(retried, file =>
        {
            Assert.Equal(1, file.Attempts);
            Assert.True(file.NextAttemptAtUtc > beforeRetry.AddSeconds(29));
        });
        Assert.Equal(1, await TurnsAsync(host, acme));

        // La cola se atrasa: los archivos de Acme vencieron hace más de 2 minutos, pero su cadena sigue en la cola con la
        // marca del turno vigente, así que el rescate no le suma otra.
        transport.Unavailable = false;
        await InTenantAsync(host, acme, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async c =>
        {
            await Db(sp).Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppChatFiles" SET "NextAttemptAtUtc" = now() - interval '3 minutes'
                WHERE "TenantId" = {acme} AND "State" = 'Pending'
                """, c);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        await RescueAsync(host);
        Assert.Equal(1, await TurnsAsync(host, acme));
        Assert.Equal(0, await TurnsAsync(host, bosque));

        // Un turno de más (con el id de una marca vieja, o de la versión anterior, sin id) termina sin trabajar ni encolar.
        requests = transport.Requests;
        Assert.True((await ChatMediaTurns.RunAsync(host, new DownloadChatMedia(acme, Guid.NewGuid()), Ct)).IsSuccess);
        Assert.True((await ChatMediaTurns.RunAsync(host, new DownloadChatMedia(acme), Ct)).IsSuccess);
        Assert.Equal(requests, transport.Requests);
        Assert.Equal(5, await CountAsync(host, acme, WhatsAppChatFileLinkState.Stored));
        Assert.Equal(1, await TurnsAsync(host, acme));

        // El turno se pierde y su marca vence (la cola de muertos, una copia caída): el rescate lo vuelve a encolar para Acme,
        // y no para Bosque, que no tiene archivos pendientes.
        await ChatMediaTurns.LoseAsync(host, acme, Ct);
        Assert.Equal(0, await TurnsAsync(host, acme));
        await RescueAsync(host);
        Assert.Equal(1, await TurnsAsync(host, acme));
        Assert.Equal(0, await TurnsAsync(host, bosque));
        Assert.True((await ChatMediaTurns.RunQueuedAsync(host, acme, Ct)).IsSuccess);
        Assert.Equal(10, await CountAsync(host, acme, WhatsAppChatFileLinkState.Stored));
    }

    [Fact]
    public async Task A_new_file_does_not_wait_behind_a_turn_scheduled_for_a_retry()
    {
        using var transport = new SlowMetaMedia(TimeSpan.Zero) { Unavailable = true };
        await using var configured = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        await using var host = configured.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient<IWhatsAppMediaClient, WhatsAppMediaClient>().ConfigurePrimaryHttpMessageHandler(() => transport)));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phone = await ConnectAsync(owner);
        var customer = WhatsAppAttentionJourney.NewPhone();
        var clock = host.Services.GetRequiredService<TimeProvider>();

        // Meta falla: el único archivo espera su reintento y el turno queda agendado para entonces.
        await ReceiveAsync(host, anonymous, clock, phone, customer, 1);
        Assert.True((await ChatMediaTurns.RunQueuedAsync(host, tenantId, Ct)).IsSuccess);
        Assert.Equal(1, await CountAsync(host, tenantId, WhatsAppChatFileLinkState.Retrying));
        var scheduled = Assert.Single(await ChatMediaTurns.QueuedAsync(host, tenantId, Ct));
        Assert.True(scheduled.Scheduled);

        // Llega otro archivo: su turno vence ya y reemplaza al agendado, en vez de esperar el reintento.
        transport.Unavailable = false;
        await ReceiveAsync(host, anonymous, clock, phone, customer, 1);
        var now = Assert.Single(await ChatMediaTurns.QueuedAsync(host, tenantId, Ct), turn => !turn.Scheduled);
        Assert.True((await ChatMediaTurns.RunAsync(host, new DownloadChatMedia(tenantId, now.TurnId), Ct)).IsSuccess);
        Assert.Equal(1, await CountAsync(host, tenantId, WhatsAppChatFileLinkState.Stored));

        // El agendado ya no es el vigente: cuando llega termina sin trabajar.
        var requests = transport.Requests;
        var queued = (await ChatMediaTurns.QueuedAsync(host, tenantId, Ct)).Select(turn => turn.EnvelopeId).Order().ToArray();
        Assert.True((await ChatMediaTurns.RunAsync(host, new DownloadChatMedia(tenantId, scheduled.TurnId), Ct)).IsSuccess);
        Assert.Equal(requests, transport.Requests);
        Assert.Equal(queued, (await ChatMediaTurns.QueuedAsync(host, tenantId, Ct)).Select(turn => turn.EnvelopeId).Order().ToArray());
        Assert.Equal(1, await CountAsync(host, tenantId, WhatsAppChatFileLinkState.Retrying));
    }

    [Fact]
    public async Task Wolverine_needs_the_rescue_when_the_other_producer_aborts_after_the_last_attachment_commits()
    {
        using var transport = new SlowMetaMedia(TimeSpan.Zero);
        await using var configured = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        await using var host = configured.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient<IWhatsAppMediaClient, WhatsAppMediaClient>().ConfigurePrimaryHttpMessageHandler(() => transport)));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phone = await ConnectAsync(owner);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var producer = InTenantAsync(host, tenant, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var turn = await sp.GetRequiredService<IOrganizationTurnQueue>()
                .TrySendAsync(id => new DownloadChatMedia(tenant, id), TimeSpan.Zero, token);
            Assert.NotNull(turn);
            held.SetResult();
            await release.Task.WaitAsync(TimeSpan.FromSeconds(45), token);
            return Result.Failure(Error.Conflict("Test.Abort", "Rollback."));
        }, CommitPolicy.OnSuccess, Ct));
        try
        {
            await held.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
            await ReceiveAsync(host, anonymous, host.Services.GetRequiredService<TimeProvider>(), phone,
                WhatsAppAttentionJourney.NewPhone(), 1);
        }
        finally
        {
            release.TrySetResult();
        }
        Assert.True((await producer).IsFailure);
        Assert.Equal(1, await CountAsync(host, tenant, WhatsAppChatFileLinkState.Pending));
        Assert.Equal(0, await TurnsAsync(host, tenant));

        // Solo se adelanta el vencimiento para la comprobación del rescate que sigue activo en la ruta anterior.
        await InTenantAsync(host, tenant, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            Assert.Equal(1, await Db(sp).Database.ExecuteSqlAsync($"""
                UPDATE tenant."WhatsAppChatFiles" SET "NextAttemptAtUtc" = now() - interval '3 minutes'
                WHERE "TenantId" = {tenant} AND "State" = 'Pending'
                """, token));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct));
        await RescueAsync(host);
        var rescued = Assert.Single(await ChatMediaTurns.QueuedAsync(host, tenant, Ct));
        Assert.True((await ChatMediaTurns.RunAsync(host, new DownloadChatMedia(tenant, rescued.TurnId), Ct)).IsSuccess);
        Assert.Equal(1, await CountAsync(host, tenant, WhatsAppChatFileLinkState.Stored));
    }

    [Fact]
    public async Task A_locked_last_file_retries_the_same_turn_without_creating_immediate_successors()
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        using var transport = new SlowMetaMedia(TimeSpan.Zero);
        await using var configured = WhatsAppAttentionJourney.Host(factory, new FakeGraph()).WithFakeCloud();
        await using var host = configured.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddHttpClient<IWhatsAppMediaClient, WhatsAppMediaClient>().ConfigurePrimaryHttpMessageHandler(() => transport)));
        using var owner = WhatsAppAttentionJourney.Client(host);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (_, tenant) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        var phone = await ConnectAsync(owner);
        await ReceiveAsync(host, anonymous, host.Services.GetRequiredService<TimeProvider>(), phone, WhatsAppAttentionJourney.NewPhone(), 1);
        var turns = new OrganizationTurnEnvelopes("whatsapp", ChatMediaTurns.Identity);
        var locked = await InTenantAsync(host, tenant, sp => sp.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var file = await Db(sp).Set<WhatsAppChatFile>().AsNoTracking().SingleAsync(token);
            var links = sp.GetRequiredService<Application.Modules.WhatsApp.Interfaces.Persistence.IWhatsAppChatFileRepository>();
            Assert.NotNull(await links.FindForUpdateAsync(file.Id, token));
            var turn = Assert.Single(await turns.QueuedAsync(host, tenant, token));
            var id = Assert.IsType<Guid>(turn.TurnId);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                ChatMediaTurns.RunAsync(host, new DownloadChatMedia(tenant, id), token));
            Assert.Equal(id, Assert.Single(await turns.QueuedAsync(host, tenant, token)).TurnId);
            Assert.Equal(0, transport.Requests);
            return Result.Success();
        }, CommitPolicy.OnSuccess, limit.Token));
        Assert.True(locked.IsSuccess);
        var last = Assert.Single(await turns.QueuedAsync(host, tenant, Ct));
        await turns.RemoveAsync(host, last, Ct);
        Assert.True((await ChatMediaTurns.RunAsync(host, new DownloadChatMedia(tenant, last.TurnId), Ct)).IsSuccess);
        Assert.Equal(1, await CountAsync(host, tenant, WhatsAppChatFileLinkState.Stored));
        Assert.Equal(2, transport.Requests); // Metadatos y contenido de una sola descarga.
        Assert.Empty(await turns.QueuedAsync(host, tenant, Ct));
    }

    private static async Task RescueAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<WhatsAppChatMediaRescueJob>().RunAsync(Ct);
    }

    private static async Task<string> ConnectAsync(HttpClient owner)
    {
        var phoneId = RandomNumberGenerator.GetInt32(100_000_000, int.MaxValue).ToString(CultureInfo.InvariantCulture);
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneId, Ct);
        Assert.True(connected.IsSuccessStatusCode);
        return phoneId;
    }

    private static async Task ReceiveAsync(WebApplicationFactory<Program> host, HttpClient anonymous, TimeProvider clock,
        string phoneId, string from, int count)
    {
        var timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = "waba-" + phoneId, changes = new[] { new { field = "messages", value = new
            {
                metadata = new { phone_number_id = phoneId },
                messages = Enumerable.Range(0, count).Select(_ => new
                {
                    id = "wamid.fairness." + Guid.NewGuid().ToString("N"),
                    from = from.TrimStart('+'),
                    type = "document",
                    timestamp,
                    document = new { id = MediaId, filename = "pedido.txt", mime_type = "text/plain", sha256 = Convert.ToBase64String(Digest) },
                }).ToArray(),
            } } } } },
        });
        using var accepted = await WhatsAppAttentionJourney.WebhookAsync(anonymous, body, Ct);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await WhatsAppAttentionJourney.ProcessInboundAsync(host, Ct);
    }

    private static Task<int> CountAsync(WebApplicationFactory<Program> host, Guid tenantId, WhatsAppChatFileLinkState state) =>
        InTenantAsync(host, tenantId, sp => Db(sp).Set<WhatsAppChatFile>().CountAsync(file => file.State == state, Ct));

    /// <summary>Los turnos de la organización en la cola <c>whatsapp</c>, inmediatos y agendados.</summary>
    private static async Task<long> TurnsAsync(WebApplicationFactory<Program> host, Guid tenantId) =>
        (await ChatMediaTurns.QueuedAsync(host, tenantId, Ct)).Count;

    private static ApplicationDbContext Db(IServiceProvider sp) => sp.GetRequiredService<ApplicationDbContext>();

    private static async Task<T> InTenantAsync<T>(WebApplicationFactory<Program> host, Guid id, Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var enter = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(id);
        return await work(scope.ServiceProvider);
    }

    /// <summary>Meta lento: cada pedido tarda <paramref name="delay"/>, y responde 503 mientras <see cref="Unavailable"/>.</summary>
    private sealed class SlowMetaMedia(TimeSpan delay) : HttpMessageHandler
    {
        private int _requests;

        public bool Unavailable { get; set; }

        public int Requests => Volatile.Read(ref _requests);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref _requests);
            await Task.Delay(delay, ct);
            var uri = request.RequestUri!;
            if (Unavailable) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

            if (uri.Host == "graph.facebook.com")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new
                    {
                        id = MediaId,
                        url = "https://lookaside.fbsbx.com/fairness-file",
                        mime_type = "text/plain",
                        file_size = Bytes.Length,
                        sha256 = Convert.ToHexStringLower(Digest),
                    }),
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Bytes) };
        }
    }
}
