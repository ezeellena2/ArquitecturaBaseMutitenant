using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

// La difusión cuyo número deja de mandar con mensajes en la cola: sigue por otro de la organización o queda en pausa.
public sealed partial class WhatsAppBroadcastTests
{
    /// <summary>Por qué lo encolado quedó atado a un número que ya no es el que manda.</summary>
    public enum NumberChange { Disconnected, NeedsReconnection, EarlierOneIsBack }

    [Theory]
    [InlineData(NumberChange.Disconnected, false)]
    [InlineData(NumberChange.Disconnected, true)]
    [InlineData(NumberChange.NeedsReconnection, false)]
    [InlineData(NumberChange.EarlierOneIsBack, false)]
    public async Task What_a_number_that_no_longer_sends_left_in_the_queue_goes_out_once_by_the_one_that_does(NumberChange change, bool moduleOff)
    {
        const string template = "promo_dos_numeros";
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var neighbor = WhatsAppAttentionJourney.Client(host);
        await WhatsAppAttentionJourney.OrganizationAsync(factory, host, neighbor, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto, caro) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var neighborId = await StageDueBroadcastAsync(host, neighbor, anonymous, "Promo de al lado", "promo_de_al_lado", caro);
        var numbers = await StageTwoNumbersAsync(host, owner, anonymous, "Promo dos numeros", template, ana, beto);
        if (change == NumberChange.EarlierOneIsBack) await ChangeNumberAsync(host, tenantId, numbers.First, number => number.MarkReconnectRequired());
        // Una difusión para cada persona: el aviso tiene que resolver las dos, no una por vez.
        var ids = new[] { await CreateAsync(owner, numbers.TemplateId, null, ana), await CreateAsync(owner, numbers.TemplateId, null, beto) }
            .Select(created => created.GetProperty("id").GetGuid()).ToArray();
        await DispatchAsync(host);
        await AssertStatesAsync(WhatsAppBroadcastStatus.Sending, "Queued");

        if (change == NumberChange.Disconnected) await DisconnectAsync(owner, numbers.FirstChannelId, numbers.FirstVersion);
        else if (change == NumberChange.NeedsReconnection) await ChangeNumberAsync(host, tenantId, numbers.First, number => number.MarkReconnectRequired());
        else await ChangeNumberAsync(host, tenantId, numbers.First, number => number.ApplyCheck(true, WhatsAppQualityRating.Unknown,
            host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));

        // Al tocarles salir, nadie se pierde ni gasta un intento: esperan en la cola. Lo de la vecina sale.
        await DeliverAsync(host);
        Assert.Equal((0, 0, 1), (meta.Count(ana, template), meta.Count(beto, template), meta.Count(caro, "promo_de_al_lado")));
        var held = (await QueuedAsync(host)).Where(value => value.Message.BroadcastId is { } id && ids.Contains(id)).Select(value => value.Row).ToArray();
        Assert.Equal(2, held.Length);
        Assert.All(held, row => Assert.Equal((OutboxStatus.Pending, 0, WhatsAppBroadcastPermit.ChannelBlocked), (row.Status, row.Attempts, row.LastErrorCode)));
        await AssertStatesAsync(WhatsAppBroadcastStatus.Sending, "Queued");

        if (moduleOff)
        {
            // Apagado, un solo aviso devuelve las dos difusiones y no sale nada hasta que se prende.
            await SetModuleEnabledAsync(host, tenantId, false);
            await DispatchAsync(host);
            await DeliverAsync(host);
            await AssertStatesAsync(WhatsAppBroadcastStatus.Sending, "Pending");
            await SetModuleEnabledAsync(host, tenantId, true);
        }

        // Con los avisos que quedaron alcanza, y volver a mirar no repite nada.
        for (var run = 0; run < 2; run++)
        {
            await DispatchAsync(host);
            await DeliverAsync(host);
            var sender = change == NumberChange.EarlierOneIsBack ? numbers.First : numbers.Second;
            Assert.Equal([sender], meta.NumbersOf(ana, template));
            Assert.Equal([sender], meta.NumbersOf(beto, template));
            await AssertStatesAsync(WhatsAppBroadcastStatus.Sent, "Sent");
        }
        Assert.Equal((1, "Sent"), (meta.Count(caro, "promo_de_al_lado"), Status(await DetailAsync(neighbor, neighborId))));

        async Task AssertStatesAsync(WhatsAppBroadcastStatus status, string recipients)
        {
            foreach (var id in ids) Assert.Equal((status, null, recipients), await BroadcastStateAsync(host, tenantId, id));
        }
    }

    [Fact]
    public async Task Two_runs_at_once_move_the_queue_of_a_disconnected_number_only_once()
    {
        const string template = "promo_dos_vueltas";
        var id = Guid.Empty;
        var hold = new CommitHold(context => id != Guid.Empty && context.ChangeTracker.Entries<WhatsAppBroadcastRecipient>()
            .Any(entry => entry.Entity.BroadcastId == id && entry.Entity is { Status: WhatsAppRecipientStatus.Pending, OutboxMessageId: null }));
        var meta = new FakeMeta();
        await using var single = MetaHost(meta);
        await using var host = single.WithWebHostBuilder(hold.Install);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var numbers = await StageTwoNumbersAsync(host, owner, anonymous, "Promo dos vueltas", template, ana, beto);
        var broadcastId = (await CreateAsync(owner, numbers.TemplateId, null)).GetProperty("id").GetGuid();
        await DispatchAsync(host);
        await DisconnectAsync(owner, numbers.FirstChannelId, numbers.FirstVersion);
        await DeliverAsync(host);

        // Dos copias a la vez miran la misma organización.
        id = broadcastId;
        var (first, second) = await hold.RaceAsync(host.Services, RunAsync, RunAsync, Ct);
        Assert.True(hold.SecondWaited, "La segunda vuelta no esperó a la que estaba devolviendo la cola.");
        Assert.Equal((true, true), (await first, await second));
        Assert.Equal(2, await QueuedCountAsync(host, tenantId, broadcastId));
        await DeliverAsync(host);
        Assert.Equal([numbers.Second], meta.NumbersOf(ana, template));
        Assert.Equal([numbers.Second], meta.NumbersOf(beto, template));

        async Task<bool> RunAsync()
        {
            await ReviewAsync(host, tenantId, broadcastId);
            return true;
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task A_broadcast_that_no_number_can_send_waits_in_pause_without_losing_anyone(bool queued, bool anotherUnderReview)
    {
        const string template = "promo_sin_numero";
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo sin numero", template, ana, beto);
        if (queued) await DispatchAsync(host);
        var number = Assert.Single((await JsonAsync(owner.GetAsync("/api/organization/whatsapp/numbers", Ct))).GetProperty("numbers")
            .GetProperty("items").EnumerateArray());
        // El otro número es de una cuenta donde Meta todavía revisa la plantilla: por ahí tampoco sale.
        var next = WhatsAppAttentionJourney.NewNumberId();
        if (anotherUnderReview) await ConnectNextAsync();
        await DisconnectAsync(owner, number.GetProperty("id").GetGuid(), number.GetProperty("version").GetUInt32());
        // En un despliegue convive la versión anterior, que daría por no enviados a los pendientes: sin números, su función no se la
        // muestra. Con otro conectado y algo pendiente sí, porque esa versión no distingue una plantilla que Meta todavía revisa.
        if (queued || !anotherUnderReview)
            await using (var scope = host.Services.CreateAsyncScope())
                Assert.DoesNotContain(tenantId, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.SqlQuery<Guid>(
                    $"""SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_due_broadcasts(now()) AS id""").ToArrayAsync(Ct));

        await DeliverAsync(host);
        await DispatchAsync(host);
        Assert.Equal((WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.ChannelUnavailable, "Pending, Pending"),
            await BroadcastStateAsync(host, tenantId, id));
        Assert.Equal((0, 0), (meta.Count(ana, template), meta.Count(beto, template)));
        var paused = (await DetailAsync(owner, id)).GetProperty("broadcast");
        Assert.Equal(("ChannelUnavailable", false), (paused.GetProperty("pause").GetProperty("reason").GetString(),
            paused.GetProperty("pause").GetProperty("canResume").GetBoolean()));

        // Ya en pausa y sin cola, la organización no aparece en cada vuelta de una copia de la versión anterior, y acá no queda ningún aviso
        // que la mire: solo el de su cierre.
        await using (var scope = host.Services.CreateAsyncScope())
            Assert.DoesNotContain(tenantId, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Database.SqlQuery<Guid>(
                $"""SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_broadcast_work(now()) AS id""").ToArrayAsync(Ct));
        Assert.Equal(new TriggerWhatsAppBroadcast(tenantId, id, 1, Closing: true), Assert.Single(SignalQueue.Of(host).Pending).Message);

        // Con otro número y la plantilla aprobada en su cuenta, alguien la reanuda y cada persona recibe uno.
        if (!anotherUnderReview) await ConnectNextAsync();
        Assert.False(await CanResumeAsync(owner, id));
        await ApproveInAccountAsync(owner, next, template);
        Assert.True(await CanResumeAsync(owner, id));
        using (var resumed = await ResumeAsync(owner, id)) Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        await DispatchAsync(host);
        await DeliverAsync(host);
        Assert.Equal([next], meta.NumbersOf(ana, template));
        Assert.Equal([next], meta.NumbersOf(beto, template));

        async Task ConnectNextAsync()
        {
            using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, next, Ct);
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
            await IssueInAccountAsync(host, next, template);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Connecting_the_same_number_again_sends_the_broadcast_it_left_behind(bool pausedMeanwhile)
    {
        const string template = "promo_reconectada";
        var meta = new FakeMeta();
        await using var host = MetaHost(meta);
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(factory, host, owner, Ct);
        using var anonymous = WhatsAppAttentionJourney.Client(host);
        var (ana, beto) = (WhatsAppAttentionJourney.NewPhone(), WhatsAppAttentionJourney.NewPhone());
        var id = await StageDueBroadcastAsync(host, owner, anonymous, "Promo reconectada", template, ana, beto);
        var phoneNumberId = await PhoneNumberIdAsync(host, tenantId);
        var number = Assert.Single((await JsonAsync(owner.GetAsync("/api/organization/whatsapp/numbers", Ct))).GetProperty("numbers")
            .GetProperty("items").EnumerateArray());
        await DisconnectAsync(owner, number.GetProperty("id").GetGuid(), number.GetProperty("version").GetUInt32());

        if (pausedMeanwhile)
        {
            await DispatchAsync(host);
            Assert.Equal((WhatsAppBroadcastStatus.Paused, WhatsAppBroadcastPauseReason.ChannelUnavailable, "Pending, Pending"),
                await BroadcastStateAsync(host, tenantId, id));
            Assert.False(await CanResumeAsync(owner, id));
        }

        SignalQueue.Of(host).Lose(message => message is RecheckWhatsAppBroadcasts);
        using (var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, phoneNumberId, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        Assert.Equal(new RecheckWhatsAppBroadcasts(tenantId), Assert.Single(SignalQueue.Of(host).Pending,
            signal => signal.Message is RecheckWhatsAppBroadcasts).Message);
        if (pausedMeanwhile)
        {
            Assert.True(await CanResumeAsync(owner, id));
            using var resumed = await ResumeAsync(owner, id);
            Assert.Equal(HttpStatusCode.OK, resumed.StatusCode);
        }

        // Si no se la miró mientras estaba desconectado (una programada para después), sale sola.
        await DispatchAsync(host);
        await DeliverAsync(host);
        Assert.Equal((WhatsAppBroadcastStatus.Sent, null, "Sent, Sent"), await BroadcastStateAsync(host, tenantId, id));
        Assert.Equal([phoneNumberId], meta.NumbersOf(ana, template));
        Assert.Equal([phoneNumberId], meta.NumbersOf(beto, template));
    }

    /// <summary>
    /// Dos números de la misma cuenta de Meta, con la plantilla aprobada; el primero que se conectó es el que manda. Cada contacto
    /// lleva su teléfono como etiqueta, para poder mandarle una difusión solo a esa persona.
    /// </summary>
    private static async Task<(string First, string Second, Guid FirstChannelId, uint FirstVersion, Guid TemplateId)> StageTwoNumbersAsync(
        WebApplicationFactory<Program> host, HttpClient owner, HttpClient anonymous, string templateName, string metaName, params string[] phones)
    {
        var (first, second) = (WhatsAppAttentionJourney.NewNumberId(), WhatsAppAttentionJourney.NewNumberId());
        var channel = await JsonAsync(WhatsAppAttentionJourney.ConnectAsync(owner, first, Ct));
        using (var connected = await WhatsAppAttentionJourney.PostAsync(owner, "/api/organization/whatsapp/numbers",
            new { code = "signup-code-" + second, phoneNumberId = second, wabaId = "waba-" + first, coexistence = false }, Ct))
            Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var templateId = await TemplateAsync(owner, templateName, "Marketing", "Hola, tenés {{1}} de descuento.");
        await WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + first, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 1L, message_template_name = metaName, message_template_language = "es_AR", reason = "NONE" });
        foreach (var phone in phones)
        {
            await WhatsAppAttentionJourney.ReceiveAsync(host, anonymous, first, phone, "Hola", Ct);
            await ConsentAsync(owner, phone, "Accepted", [phone]);
        }
        return (first, second, channel.GetProperty("id").GetGuid(), channel.GetProperty("version").GetUInt32(), templateId);
    }

    /// <summary>La plantilla ya emitida en la cuenta de ese número, como la deja la sincronización: Meta todavía la revisa.</summary>
    private static async Task IssueInAccountAsync(WebApplicationFactory<Program> host, string phoneNumberId, string metaName)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        db.Set<WhatsAppTemplateState>().Add(WhatsAppTemplateState.CreateIssued("waba-" + phoneNumberId, metaName, "es_AR",
            WhatsAppTemplateCategory.Marketing, scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync(Ct);
    }

    private static Task ApproveInAccountAsync(HttpClient owner, string phoneNumberId, string metaName) =>
        WhatsAppTemplateManagementTests.TemplateWebhookAsync(owner, "waba-" + phoneNumberId, "message_template_status_update",
            new { @event = "APPROVED", message_template_id = 2L, message_template_name = metaName, message_template_language = "es_AR", reason = "NONE" });

    private static async Task DisconnectAsync(HttpClient owner, Guid channelId, uint version)
    {
        using var disconnected = await owner.DeleteAsync($"/api/organization/whatsapp/numbers/{channelId}?version={version}", Ct);
        Assert.Equal(HttpStatusCode.NoContent, disconnected.StatusCode);
    }

    /// <summary>Lo que Meta informa de un número, como lo deja el webhook o un envío rechazado.</summary>
    private static async Task ChangeNumberAsync(WebApplicationFactory<Program> host, Guid tenantId, string phoneNumberId, Func<WhatsAppChannel, bool> change)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var channel = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>()
                .SingleAsync(value => value.PhoneNumberId == phoneNumberId, ct);
            Assert.True(change(channel));
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId,
                "WhatsApp broadcast number fixture", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
    }
}
