using System.Globalization;
using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using ConnectedOrganization = ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp.FlowRetirementWorld.ConnectedOrganization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// A una organización en mantenimiento o con sus datos sin responder (E10-H, K1) le siguen escribiendo. El webhook lo acepta y lo guarda,
/// espera sin gastar intentos y entra solo cuando vuelve, una vez y en orden. Las demás se atienden mientras tanto. Va con RabbitMQ real y el
/// tiempo de <see cref="FlowRetirementWorld"/>. El mantenimiento espera quince minutos, porque avisa quien lo termina, y una base que no
/// responde, uno.
/// </summary>
public sealed class WhatsAppInboundPauseTests
{
    private const string Contract = "whatsapp.drain-inbound";

    [Theory]
    [InlineData("emergency")]
    [InlineData("expired")]
    [InlineData("assistant-expired")]
    [InlineData("maintenance")]
    [InlineData("second-cut")]
    public Task Technical_pause_preserves_order_and_checks_each_bot_dispatch(string scenario) => CheckRecoveryAsync(scenario);

    [Theory]
    [InlineData("reconnect")]
    [InlineData("second-maintenance")]
    [InlineData("quota")]
    [InlineData("free")]
    public Task Technical_pause_rechecks_number_and_maintenance_before_sending(string scenario) => CheckRecoveryAsync(scenario);

    private async Task CheckRecoveryAsync(string scenario)
    {
        var clock = new RoundClock();
        var arrivals = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var half = new HalfwayConsumer { Observed = arrivals.Enqueue };
        var posts = 0;
        void Configure(IWebHostBuilder builder)
        {
            Simulate(builder);
            half.Install(builder);
            clock.Install(builder);
            builder.ConfigureTestServices(services => services.AddHttpClient<WhatsAppCloudClient>()
                .AddHttpMessageHandler(() => new CountPosts(() => Interlocked.Increment(ref posts))));
        }

        await using var world = await FlowRetirementWorld.StartAsync(transport: false, Configure);
        await using var other = world.NewHost(transport: false, Configure);
        var organization = await world.OrganizationAsync();
        var settings = new[] { world.Host, other }.Select(host => host.Services.GetRequiredService<IConfiguration>()).ToArray();
        void Cut(bool cut)
        {
            foreach (var config in settings) config["FeatureManagement:whatsapp"] = cut ? "false" : "true";
        }

        clock.Freeze(TimeSpan.Zero);
        if (scenario == "emergency") Cut(true);
        else _availability.Set(organization.Id, TenantAvailabilityState.Maintenance);
        var phone = NewPhone();
        // La única respuesta se prepara con segundos de ventana por delante, sin agotar la vigencia propia del bot.
        var age = scenario is "expired" or "assistant-expired" ? (int)(WhatsAppChatBase.Window - WaitOf(TenantAvailabilityState.Maintenance)).TotalSeconds - 30 : 10;
        var first = Text(phone, "Hola", age + 2);
        var last = Text(phone, "¿Abren hoy?", age);
        await ReceiveAsync(world, organization, first, last);
        await ReceiveAsync(other, organization, first);
        await WhatsAppAttentionJourney.ProcessInboundAsync(world.Host, Ct);
        var queued = await QueuedAsync(world, organization);
        Assert.Equal(2, queued.Length);
        Assert.All(queued, entry => Assert.Equal((0, WhatsAppMessageStatus.Pending), (entry.Attempts, entry.Status)));
        Assert.Empty(arrivals);
        var signal = Assert.Single(await SignalsAsync(world, organization)).Message;
        Cut(false);
        _availability.Reopen(organization.Id);
        clock.Freeze(RoundOf(TenantAvailabilityState.Maintenance));
        await Task.WhenAll(DrainAsync(world.Host, signal), DrainAsync(other, signal));
        await ReceiveAsync(other, organization, last);
        await DrainAsync(other, signal);
        Assert.Equal(queued.Select(entry => entry.Wamid), arrivals);
        Assert.Equal(["Hola", "¿Abren hoy?"], await TextsAsync(world, organization));

        await using var scope = world.Host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organization.Id);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var outbound = await db.Set<WhatsAppChatMessage>().AsNoTracking()
            .SingleAsync(row => row.Direction == WhatsAppMessageDirection.Outbound, Ct);
        Assert.NotNull(outbound.OutboxMessageId);
        if (scenario == "assistant-expired")
            await world.SaveAsync(organization.Id, async (services, token) =>
            {
                var open = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChat>().SingleAsync(token);
                open.ChangeAttention(WhatsAppAttentionMode.Assistant, pinned: false, changedBy: null, clock.GetUtcNow().UtcDateTime);
                open.TrackAutomaticReply(outbound.OutboxMessageId.Value);
            });
        if (scenario is "expired" or "assistant-expired")
        {
            var deadline = Assert.NotNull((await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(Ct)).WindowOpenUntilUtc);
            clock.Freeze(deadline - clock.GetUtcNow().UtcDateTime);
        }
        if (scenario is "reconnect" or "quota" or "free")
            await world.SaveAsync(null, async (services, token) =>
            {
                var channel = await services.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChannel>()
                    .SingleAsync(row => row.Id == organization.Channel.Id, token);
                Assert.True(scenario == "reconnect" ? channel.MarkReconnectRequired() : channel.ApplyPayment(false));
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                    AuditActorKind.System, Guid.Empty, organization.Id, "Cambio de estado de prueba", clock.GetUtcNow().UtcDateTime));
            });
        if (scenario == "quota") await WhatsAppAttentionJourney.SpendFreeServiceQuotaAsync(world.Host.Services, organization.Channel.Id, Ct);
        if (scenario == "second-cut") Cut(true);
        if (scenario == "second-maintenance") _availability.Set(organization.Id, TenantAvailabilityState.Maintenance);
        await Task.WhenAll(WhatsAppFormSendTests.DrainOutboxAsync(world.Host.Services), WhatsAppFormSendTests.DrainOutboxAsync(other.Services));
        if (scenario is "second-cut" or "second-maintenance")
        {
            Assert.Equal(0, posts);
            var pending = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == outbound.OutboxMessageId, Ct);
            Assert.Equal(0, pending.Attempts);
            Cut(false);
            _availability.Reopen(organization.Id);
            clock.Freeze(TimeSpan.FromMinutes(1));
            await WhatsAppFormSendTests.DrainOutboxAsync(other.Services);
        }
        var blocked = scenario is "expired" or "assistant-expired" or "reconnect" or "quota";
        Assert.Equal(blocked ? 0 : 1, posts);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(Ct);
        if (blocked) Assert.NotNull(chat.WaitsForPersonSince(assistantAttends: true));
        Assert.Equal(scenario == "assistant-expired", chat.WaitingAfterPauseMessageId is not null);
        Assert.Null(chat.AssigneeUserId);
    }

    private sealed class CountPosts(Action observed) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            observed();
            return base.SendAsync(request, cancellationToken);
        }
    }

    private readonly SimulatedTenantAvailability _availability = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTime UtcNow => FlowRetirementWorld.UtcNow;

    private static TimeSpan WaitOf(TenantAvailabilityState state) =>
        TimeSpan.FromMinutes(state == TenantAvailabilityState.Maintenance ? 15 : 1);

    /// <summary>La espera de una vuelta, ya vencida.</summary>
    private static TimeSpan RoundOf(TenantAvailabilityState state) => WaitOf(state) + TimeSpan.FromSeconds(1);

    [Theory]
    [InlineData(TenantAvailabilityState.Maintenance)]
    [InlineData(TenantAvailabilityState.DataUnavailable)]
    public async Task What_it_receives_waits_without_spending_attempts_and_enters_once_and_in_order_when_it_is_back(TenantAvailabilityState state)
    {
        await using var world = await FlowRetirementWorld.StartAsync(configure: Simulate);
        await using var second = world.NewHost(configure: Simulate);
        await Task.WhenAll(FlowRetirementWorld.RunAsync(world.Host), FlowRetirementWorld.RunAsync(second));
        var paused = await world.OrganizationAsync();
        var neighbor = await world.OrganizationAsync("Vecina");
        _availability.Set(paused.Id, state);

        // Una persona escribe tres veces y otra una, y Meta repite cada aviso.
        var (insistent, other) = (NewPhone(), NewPhone());
        string[] texts = ["Hola", "Quería hacer un pedido", "Dos bolsas"];
        object[] received = [.. texts.Select((text, index) => Text(insistent, text, secondsAgo: 30 - index)), Text(other, "¿Están abiertos?", 20)];
        foreach (var message in received)
            for (var delivery = 0; delivery < 2; delivery++) await ReceiveAsync(world, paused, message);
        await ReceiveAsync(world, neighbor, Text(insistent, "Hola, vecina", 10));

        // Diez vueltas, más que los ocho intentos que tiene una entrada. En cada una, todo espera a la próxima hora de su pausa.
        for (var round = 0; round < 10; round++)
        {
            var (hour, _) = await AssertWaitsAsync(world, paused, entries: 4);
            Assert.Equal(0, hour.Ticks % WaitOf(state).Ticks);
            Assert.True(hour <= UtcNow + WaitOf(state), $"It waits until {hour:O}, more than one round.");
            await world.AdvanceAsync(RoundOf(state));
        }

        var (_, signal) = await AssertWaitsAsync(world, paused, entries: 4);
        Assert.All(await QueuedAsync(world, paused), entry => Assert.NotNull(entry.EncryptedText));
        Assert.Empty(await TextsAsync(world, paused));
        Assert.Equal(["Hola, vecina"], await TextsAsync(world, neighbor));

        // Vuelve. La señal llega por RabbitMQ y otras dos veces a la vez, una a cada copia, y Meta repite un aviso.
        _availability.Reopen(paused.Id);
        await world.AdvanceAsync(RoundOf(state));
        await Task.WhenAll(DrainAsync(world.Host, signal), DrainAsync(second, signal));
        await ReceiveAsync(world, paused, received[0]);
        await world.QuietAsync();

        Assert.Equal(texts.Append("¿Están abiertos?").Order(), (await TextsAsync(world, paused)).Order());
        var entries = await QueuedAsync(world, paused);
        Assert.Equal(4, entries.Length);
        Assert.All(entries, entry => Assert.Equal((1, WhatsAppMessageStatus.Processed), (entry.Attempts, entry.Status)));
        AssertEnteredInOrder(entries, received[..3]);
        Assert.Empty(await SignalsAsync(world, paused));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Losing_its_data_halfway_through_an_entry_is_not_an_attempt_either(bool formReply)
    {
        var halfway = new HalfwayConsumer();
        await using var world = await FlowRetirementWorld.StartAsync(configure: builder =>
        {
            Simulate(builder);
            halfway.Install(builder);
        });
        await FlowRetirementWorld.RunAsync(world.Host);
        var organization = await world.OrganizationAsync();
        var falls = 0;
        void Fall()
        {
            falls++;
            _availability.Set(organization.Id, TenantAvailabilityState.DataUnavailable);
        }

        // Cuando se pregunta, la organización responde. Se cae mientras guarda.
        var send = await world.SendAsync(organization, await world.FlowAsync(organization, Guid.CreateVersion7(), retired: false), TimeSpan.FromHours(3));
        if (formReply)
        {
            world.Records.Receiving = Fall;
            world.Records.Failure = Error.ServiceUnavailable("Test.DataUnavailable", "The database went away.");
            await ReceiveAsync(world, organization, FormReply(send));
        }
        else
        {
            halfway.Consuming = () =>
            {
                Fall();
                throw new TimeoutException("The database went away.");
            };
            await ReceiveAsync(world, organization, Text(NewPhone(), "Hola", 10));
        }

        for (var round = 1; round <= 10; round++)
        {
            await AssertWaitsAsync(world, organization, entries: 1);
            Assert.Equal(round, falls);
            _availability.Set(organization.Id, TenantAvailabilityState.Available);
            await world.AdvanceAsync(RoundOf(TenantAvailabilityState.DataUnavailable));
        }

        await AssertWaitsAsync(world, organization, entries: 1);
        (halfway.Consuming, world.Records.Receiving, world.Records.Failure) = (null, null, null);
        _availability.Set(organization.Id, TenantAvailabilityState.Available);
        await world.AdvanceAsync(RoundOf(TenantAvailabilityState.DataUnavailable));
        await world.QuietAsync();

        var entry = Assert.Single(await QueuedAsync(world, organization));
        Assert.Equal((1, WhatsAppMessageStatus.Processed), (entry.Attempts, entry.Status));
        if (formReply) Assert.Equal([$"whatsapp:{send.SessionId:D}"], world.Records.Saved);
        else Assert.Equal(["Hola"], await TextsAsync(world, organization));
        Assert.Empty(await SignalsAsync(world, organization));
    }

    [Fact]
    public async Task A_form_reply_a_button_and_delivery_statuses_wait_too_and_the_reply_is_not_given_up_for_being_old()
    {
        await using var world = await FlowRetirementWorld.StartAsync(configure: Simulate);
        await FlowRetirementWorld.RunAsync(world.Host);
        var organization = await world.OrganizationAsync();
        var send = await world.SendAsync(organization, await world.FlowAsync(organization, Guid.CreateVersion7(), retired: false), TimeSpan.FromHours(3));
        var (sentId, sentWamid) = await SentAsync(world, organization);
        _availability.Set(organization.Id, TenantAvailabilityState.Maintenance);

        await ReceiveAsync(world, organization, FormReply(send), Button(NewPhone(), "Ventas"));
        using (var client = WhatsAppAttentionJourney.Client(world.Host))
        using (var statuses = await WhatsAppAttentionJourney.WebhookAsync(client, WhatsAppAttentionJourney.Statuses(organization.Channel.PhoneNumberId,
            WhatsAppAttentionJourney.Status(sentWamid, "delivered"), WhatsAppAttentionJourney.Status(sentWamid, "read")), Ct))
            Assert.Equal(HttpStatusCode.OK, statuses.StatusCode);

        // Más de dos horas. Una respuesta que falla se da por perdida a los quince minutos, si ya gastó sus intentos.
        for (var round = 0; round < 9; round++)
        {
            await AssertWaitsAsync(world, organization, entries: 4);
            await world.AdvanceAsync(RoundOf(TenantAvailabilityState.Maintenance));
        }

        await AssertWaitsAsync(world, organization, entries: 4);
        Assert.Empty(world.Records.Saved);
        Assert.Empty(await TextsAsync(world, organization));
        Assert.Equal(WhatsAppChatMessageStatus.Pending, await StatusAsync(world, organization, sentId));

        // Al volver, Forms falla una vez: la respuesta gasta un intento y le quedan los demás.
        world.Records.Failure = Error.ServiceUnavailable("Test.Transient", "The first try failed.");
        _availability.Reopen(organization.Id);
        await world.AdvanceAsync(RoundOf(TenantAvailabilityState.Maintenance));
        await world.QuietAsync();
        Assert.Equal(["Ventas"], await TextsAsync(world, organization));
        Assert.Equal(WhatsAppChatMessageStatus.Read, await StatusAsync(world, organization, sentId));
        var reply = Assert.Single(await QueuedAsync(world, organization), entry => entry.ProcessedAtUtc is null);
        Assert.Equal((true, 1), (reply.IsFlowReply, reply.Attempts));
        Assert.NotNull(reply.NextAttemptAtUtc);

        world.Records.Failure = null;
        await world.AdvanceAsync(TimeSpan.FromMinutes(1));
        await world.QuietAsync();
        Assert.Equal([$"whatsapp:{send.SessionId:D}"], world.Records.Saved);
        Assert.All(await QueuedAsync(world, organization), entry => Assert.Equal(WhatsAppMessageStatus.Processed, entry.Status));
    }

    [Fact]
    public async Task A_long_queue_costs_a_couple_of_claims_and_one_signal_per_round_and_never_holds_up_another_organization()
    {
        var clock = new RoundClock();
        await using var world = await WithoutTransportAsync(clock);
        var paused = await world.OrganizationAsync();
        var neighbor = await world.OrganizationAsync("Vecina");
        _availability.Set(paused.Id, TenantAvailabilityState.Maintenance);
        // Más de lo que se mueve de una vez, y todo llegó antes que lo de la vecina.
        await SeedAsync(world, paused, people: 30, textsEach: 2, statuses: 1_050);
        await SeedAsync(world, neighbor, people: 1, textsEach: 1, statuses: 1);
        var drain = Assert.IsType<WhatsAppInboundDrain>(world.Host.Services.GetRequiredService<IWhatsAppInboundDrain>());

        clock.StartRound(WaitOf(TenantAvailabilityState.Maintenance));
        var (claimed, _) = await drain.ProcessBatchAsync(Ct);

        Assert.Equal(2 + 2, claimed);
        Assert.All(await QueuedAsync(world, neighbor), entry => Assert.Equal(WhatsAppMessageStatus.Processed, entry.Status));
        var waiting = await QueuedAsync(world, paused);
        Assert.Equal(1_110, waiting.Length);
        Assert.All(waiting, entry => Assert.Equal((0, null, null), (entry.Attempts, entry.LeaseId, entry.ProcessedAtUtc)));
        var dueUtc = Assert.NotNull(Assert.Single(waiting.Select(entry => entry.NextAttemptAtUtc).Distinct()));
        var first = Assert.Single(await SignalTimesAsync(world, paused));
        Assert.Equal(dueUtc, first.ResumeUntilUtc);
        var deliveryUtc = Assert.NotNull(first.DeliveryAtUtc);

        // La vuelta siguiente cuesta lo mismo. Nadie consumió la señal anterior, así que ahora hay dos.
        var round = RoundOf(TenantAvailabilityState.Maintenance);
        await world.AdvanceAsync(round);
        (claimed, _) = await drain.ProcessBatchAsync(Ct);
        Assert.Equal(2, claimed);
        var signals = await SignalTimesAsync(world, paused);
        Assert.Equal(2, signals.Length);
        Assert.Equal(dueUtc - round, signals[0].ResumeUntilUtc);
        Assert.Equal(deliveryUtc - round, signals[0].DeliveryAtUtc);
        Assert.Equal(dueUtc, signals[1].ResumeUntilUtc);
        Assert.True(signals[1].DeliveryAtUtc > signals[0].DeliveryAtUtc);

        // Al volver, lo que escribieron entra primero y cada persona conserva su orden.
        _availability.Reopen(paused.Id);
        clock.Resume();
        await world.AdvanceAsync(RoundOf(TenantAvailabilityState.Maintenance));
        await drain.ProcessBatchAsync(Ct);
        await drain.ProcessBatchAsync(Ct);
        var texts = (await QueuedAsync(world, paused)).Where(entry => entry.EventType == WhatsAppMessage.InboundEventType).ToArray();
        Assert.Equal(60, texts.Length);
        Assert.All(texts, entry => Assert.Equal((1, WhatsAppMessageStatus.Processed), (entry.Attempts, entry.Status)));
        Assert.All(texts.GroupBy(entry => entry.Wamid.Split(':')[0]), person =>
            Assert.Equal(person.OrderBy(entry => entry.ReceivedAtUtc), person.OrderBy(entry => entry.ProcessedAtUtc)));
    }

    [Theory]
    [InlineData(TenantAvailabilityState.Maintenance)]
    [InlineData(TenantAvailabilityState.DataUnavailable)]
    public async Task Two_copies_that_make_it_wait_at_once_agree_on_the_hour_and_leave_one_signal(TenantAvailabilityState state)
    {
        var postponing = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppMessage>()
            .Any(entry => entry.Entity is { Status: WhatsAppMessageStatus.Pending, LeaseId: null }));
        var clock = new RoundClock();
        await using var world = await WithoutTransportAsync(clock, postponing);
        var organization = await world.OrganizationAsync();
        await ReceiveAsync(world, organization, Text(NewPhone(), "Hola", 10));
        await ReceiveAsync(world, organization, Text(NewPhone(), "Buenas", 9));
        _availability.Set(organization.Id, state);

        // Las dos tienen que caer en la misma vuelta: la empiezan juntas.
        clock.StartRound(WaitOf(state));
        var (first, second) = (await ClaimAsync(world), await ClaimAsync(world));
        var (one, two) = await postponing.RaceAsync(world.Host.Services, () => ProcessAsync(world, first), () => ProcessAsync(world, second), Ct);

        Assert.True((await one).IsSuccess);
        Assert.True((await two).IsSuccess);
        Assert.True(postponing.SecondWaited);
        await AssertWaitsAsync(world, organization, entries: 2);
    }

    /// <summary>
    /// Ya había algo de la organización para más adelante, y no lo dejó una pausa: un mensaje que guardó una copia con el reloj adelantado,
    /// cuya señal ya pasó, o una respuesta que se devolvió a la cola. Lo que entra en pausa no puede contar con la señal de eso.
    /// </summary>
    [Theory]
    [InlineData(TenantAvailabilityState.DataUnavailable, false)]
    [InlineData(TenantAvailabilityState.Maintenance, true)]
    public async Task Something_that_waits_for_another_reason_does_not_leave_it_without_a_signal(TenantAvailabilityState state, bool formReply)
    {
        await using var world = await FlowRetirementWorld.StartAsync(configure: Simulate);
        await FlowRetirementWorld.RunAsync(world.Host);
        var organization = await world.OrganizationAsync();
        if (formReply)
        {
            // Esta copia no conoce su versión: la deja para otra.
            var flow = await world.FlowAsync(organization, Guid.CreateVersion7(), retired: false);
            var send = await world.SendAsync(organization, flow, TimeSpan.FromHours(3));
            await world.ExecuteAsync($"""UPDATE tenant."WhatsAppFlowBindings" SET "Profile" = 'flow-static-99' WHERE "Id" = '{flow.Id}'""");
            await ReceiveAsync(world, organization, FormReply(send));
        }
        else
        {
            await using var ahead = world.NewHost(transport: false, builder =>
            {
                Simulate(builder);
                WhatsAppFlowRetirementClockTests.Shift(builder, TimeSpan.FromSeconds(40));
            });
            await ReceiveAsync(ahead, organization, Text(NewPhone(), "De la copia adelantada", 10));
        }

        await world.QuietAsync();
        Assert.True(Assert.Single(await QueuedAsync(world, organization)).NextAttemptAtUtc > UtcNow);

        _availability.Set(organization.Id, state);
        await ReceiveAsync(world, organization, Text(NewPhone(), "Hola", 5));
        Assert.True(await FlowRetirementWorld.TryUntilAsync(async () =>
        {
            await world.QuietAsync();
            return (await SignalsAsync(world, organization)).Count == 1;
        }), "The paused organization does not have exactly one signal.");

        _availability.Reopen(organization.Id);
        await world.AdvanceAsync(RoundOf(state));
        await world.QuietAsync();
        Assert.Contains("Hola", await TextsAsync(world, organization));
    }

    [Theory]
    [InlineData(TenantAvailabilityState.Maintenance)]
    [InlineData(TenantAvailabilityState.DataUnavailable)]
    public async Task A_copy_running_behind_puts_the_signal_back_for_its_hour_instead_of_losing_it(TenantAvailabilityState state)
    {
        // La copia que la hizo esperar adelanta dos minutos: a las demás, su señal les llega antes de la hora.
        var clock = new RoundClock();
        await using var world = await WithoutTransportAsync(clock);
        var organization = await world.OrganizationAsync();
        await PreparePauseAsync(world, organization, state, clock, TimeSpan.FromMinutes(2));

        await using var next = world.NewHost(configure: Simulate);
        await FlowRetirementWorld.RunAsync(next);
        await world.AdvanceAsync(await HourAsync(world, organization) - UtcNow - TimeSpan.FromSeconds(30));
        await AssertWaitsAsync(world, organization, entries: 1);
        var hour = await HourAsync(world, organization);
        Assert.True(hour > UtcNow);
        Assert.InRange(Assert.NotNull(Assert.Single(await SignalsAsync(world, organization)).DeliveryAtUtc), hour.AddSeconds(-5), hour.AddSeconds(5));

        // Con la hora cumplida sigue en pausa: empieza otra vuelta, sin que quede la señal de la anterior.
        for (var round = 0; round < 3; round++)
        {
            await world.AdvanceAsync(RoundOf(state));
            await AssertWaitsAsync(world, organization, entries: 1);
        }

        _availability.Reopen(organization.Id);
        await world.AdvanceAsync(RoundOf(state));
        await world.QuietAsync();
        Assert.Equal(["Hola"], await TextsAsync(world, organization));
        Assert.Empty(await SignalsAsync(world, organization));
    }

    [Theory]
    [InlineData(TenantAvailabilityState.Maintenance)]
    [InlineData(TenantAvailabilityState.DataUnavailable)]
    public async Task Turning_the_module_off_and_on_during_the_pause_loses_nothing_that_was_waiting(TenantAvailabilityState state)
    {
        await using var world = await FlowRetirementWorld.StartAsync(configure: Simulate);
        await FlowRetirementWorld.RunAsync(world.Host);
        var organization = await world.OrganizationAsync();
        _availability.Set(organization.Id, state);
        await ReceiveAsync(world, organization, Text(NewPhone(), "Antes de apagarlo", 10));
        await AssertWaitsAsync(world, organization, entries: 1);

        // Manda el módulo apagado: lo nuevo se descarta, y lo que esperaba queda sin señal hasta que lo prendan.
        await world.SetModuleAsync(organization, enabled: false);
        await ReceiveAsync(world, organization, Text(NewPhone(), "Con el módulo apagado", 5));
        await world.AdvanceAsync(RoundOf(state));
        await world.QuietAsync();
        var held = Assert.Single(await QueuedAsync(world, organization));
        Assert.Equal((0, null), (held.Attempts, held.ProcessedAtUtc));
        Assert.True(held.NextAttemptAtUtc > UtcNow.AddMinutes(10));
        Assert.Empty(await SignalsAsync(world, organization));

        // Prendido y todavía en pausa, vuelve a la espera de la pausa.
        await world.SetModuleAsync(organization, enabled: true);
        await world.AdvanceAsync(TimeSpan.FromMinutes(15));
        await AssertWaitsAsync(world, organization, entries: 1);

        _availability.Reopen(organization.Id);
        await world.AdvanceAsync(RoundOf(state));
        await world.QuietAsync();
        Assert.Equal(["Antes de apagarlo"], await TextsAsync(world, organization));
        Assert.Empty(await SignalsAsync(world, organization));
    }

    [Theory]
    [InlineData(TenantAvailabilityState.Maintenance)]
    [InlineData(TenantAvailabilityState.DataUnavailable)]
    public async Task What_was_waiting_when_the_queues_were_lost_is_taken_up_when_a_copy_starts(TenantAvailabilityState state)
    {
        var clock = new RoundClock();
        await using var world = await WithoutTransportAsync(clock);
        var organization = await world.OrganizationAsync();
        // La copia que arranca tiene al menos un minuto antes del vencimiento incluso al cambiar de hora.
        await PreparePauseAsync(world, organization, state, clock, TimeSpan.FromMinutes(1));
        await world.LoseQueuesAsync();

        // Arranca antes de que se cumpla la hora: en ese momento no hay nada vencido.
        await using var next = world.NewHost(configure: Simulate);
        await FlowRetirementWorld.RunAsync(next);
        await FlowRetirementWorld.RecoverAsync(next);
        await world.QuietAsync();
        Assert.Empty(await TextsAsync(world, organization));

        // Deja una sola vuelta más, para cuando se cumpla la espera más larga: antes no alcanzaría para un mantenimiento.
        _availability.Reopen(organization.Id);
        await world.AdvanceAsync(TimeSpan.FromMinutes(2));
        await world.AdvanceAsync(WaitOf(TenantAvailabilityState.Maintenance));
        await world.QuietAsync();
        Assert.Equal(["Hola"], await TextsAsync(world, organization));
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(10)]
    public async Task Startup_after_queue_loss_around_the_pause_deadline_preserves_the_entry_until_reopening(int ticks)
    {
        var clock = new RoundClock();
        await using var world = await WithoutTransportAsync(clock);
        var organization = await world.OrganizationAsync();
        var dueUtc = await PreparePauseAsync(world, organization, TenantAvailabilityState.DataUnavailable, clock);
        await world.LoseQueuesAsync();

        // Un microsegundo en PostgreSQL son diez ticks. Al séptimo, la entrada ya venció pero la base aún devuelve el minuto exacto.
        var nowUtc = dueUtc.AddTicks(ticks);
        await using var next = world.NewHost(configure: builder =>
        {
            Simulate(builder);
            builder.ConfigureTestServices(services =>
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(nowUtc)))));
        });
        await FlowRetirementWorld.RunAsync(next);
        await FlowRetirementWorld.RecoverAsync(next);
        await world.QuietAsync();

        // Antes del vencimiento queda el resguardo general. Desde el vencimiento, una nueva vuelta de la organización.
        var waiting = Assert.Single(await QueuedAsync(world, organization));
        Assert.Equal((0, WhatsAppMessageStatus.Pending, null, null), (waiting.Attempts, waiting.Status, waiting.LeaseId, waiting.ProcessedAtUtc));
        Assert.Empty(await TextsAsync(world, organization));
        var signal = Assert.Single(await world.PendingAsync<DrainWhatsAppInbound>(Contract));
        Assert.True(signal.DeliveryAtUtc > nowUtc);
        Assert.Equal(ticks < 0 ? dueUtc : dueUtc.AddMinutes(1), waiting.NextAttemptAtUtc);
        Assert.Equal(ticks < 0 ? null : organization.Id, signal.Message.ReactivatedOrganizationId);

        _availability.Reopen(organization.Id);
        await world.AdvanceAsync(TimeSpan.FromMinutes(2));
        await world.AdvanceAsync(WaitOf(TenantAvailabilityState.Maintenance));
        await world.QuietAsync();
        Assert.Equal(["Hola"], await TextsAsync(world, organization));
        var processed = Assert.Single(await QueuedAsync(world, organization));
        Assert.Equal((1, WhatsAppMessageStatus.Processed), (processed.Attempts, processed.Status));
        Assert.Empty(await world.PendingAsync<DrainWhatsAppInbound>(Contract));
    }

    [Fact]
    public async Task Preparing_a_pause_stays_in_one_round_when_the_minute_changes_during_the_first_commit()
    {
        var wall = new FakeTimeProvider(new DateTimeOffset(UtcNow));
        var clock = new RoundClock(wall);
        var hold = new CommitHold(context => context.ChangeTracker.Entries<WhatsAppMessage>()
            .Any(entry => entry.Entity is { Status: WhatsAppMessageStatus.Pending, LeaseId: null }
                && entry.Entity.NextAttemptAtUtc > clock.GetUtcNow().UtcDateTime));
        await using var world = await WithoutTransportAsync(clock, hold);
        var organization = await world.OrganizationAsync();
        var now = wall.GetUtcNow();
        wall.SetUtcNow(now.AddMinutes(2).AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute)).AddSeconds(-1));

        // Entre aplazar la entrada y buscar la siguiente vence el minuto del reloj de pared.
        var (due, boundary) = await hold.RaceAsync(world.Host.Services,
            () => PreparePauseAsync(world, organization, TenantAvailabilityState.DataUnavailable, clock),
            () =>
            {
                wall.Advance(TimeSpan.FromSeconds(1));
                return Task.FromResult(wall.GetUtcNow().UtcDateTime);
            }, Ct);
        Assert.Equal(await boundary, await due);
    }

    private Task<FlowRetirementWorld> WithoutTransportAsync(RoundClock clock, CommitHold? hold = null) =>
        FlowRetirementWorld.StartAsync(transport: false, builder =>
        {
            Simulate(builder);
            hold?.Install(builder);
            clock.Install(builder);
        });

    private async Task<DateTime> PreparePauseAsync(FlowRetirementWorld world, ConnectedOrganization organization,
        TenantAvailabilityState state, RoundClock clock, TimeSpan ahead = default)
    {
        _availability.Set(organization.Id, state);
        clock.Freeze(ahead);
        await ReceiveAsync(world, organization, Text(NewPhone(), "Hola", 10));
        await WhatsAppAttentionJourney.ProcessInboundAsync(world.Host, Ct);
        var (dueUtc, signal) = await AssertWaitsAsync(world, organization, entries: 1);
        Assert.Equal(dueUtc, signal.ResumeUntilUtc);
        return dueUtc;
    }

    private void Simulate(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
        services.Replace(ServiceDescriptor.Singleton<ITenantAvailability>(_availability)));

    /// <summary>
    /// Todo lo suyo sigue en la cola sin intentos gastados, a la misma hora y con una sola señal que lo va a retomar. Entrega las dos. El
    /// tiempo también corre de verdad: si la hora se cumple justo mientras se mira, empieza otra vuelta y se mira de nuevo.
    /// </summary>
    private static async Task<(DateTime Hour, DrainWhatsAppInbound Signal)> AssertWaitsAsync(FlowRetirementWorld world,
        ConnectedOrganization organization, int entries)
    {
        WhatsAppMessage[] waiting = [];
        IReadOnlyList<(DrainWhatsAppInbound Message, DateTime? DeliveryAtUtc)> signals = [];
        var settled = await FlowRetirementWorld.TryUntilAsync(async () =>
        {
            await world.QuietAsync();
            waiting = await QueuedAsync(world, organization);
            signals = await SignalsAsync(world, organization);
            return signals.Count == 1 && waiting.Length == entries
                && waiting.All(entry => entry is { Attempts: 0, Status: WhatsAppMessageStatus.Pending, LeaseId: null, ProcessedAtUtc: null })
                && waiting.Select(entry => entry.NextAttemptAtUtc).Distinct().Count() == 1;
        });
        Assert.True(settled, $"{entries} entries should wait together with one signal. Signals: {signals.Count}. "
            + string.Join("; ", signals.Select(signal => $"resume {signal.Message.ResumeUntilUtc:O}, delivery {signal.DeliveryAtUtc:O}"))
            + ". Entries: " + string.Join("; ", waiting.Select(entry =>
                $"{entry.Status}, attempts {entry.Attempts}, leased {entry.LeaseId is not null}, next {entry.NextAttemptAtUtc:O}")));
        return (Assert.NotNull(waiting[0].NextAttemptAtUtc), signals[0].Message);
    }

    /// <summary>A qué hora se vuelve a probar lo único que tiene esperando.</summary>
    private static async Task<DateTime> HourAsync(FlowRetirementWorld world, ConnectedOrganization organization) =>
        Assert.NotNull(Assert.Single(await QueuedAsync(world, organization)).NextAttemptAtUtc);

    /// <summary>Lo que entró por la cola de esa organización, por orden de llegada. La aceptación de un envío no pasa por la cola.</summary>
    private static async Task<WhatsAppMessage[]> QueuedAsync(FlowRetirementWorld world, ConnectedOrganization organization)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking()
            .Where(message => message.ChannelId == organization.Channel.Id && message.EventType != "accepted")
            .OrderBy(message => message.ReceivedAtUtc).ThenBy(message => message.OccurredAtUtc).ToArrayAsync(Ct);
    }

    /// <summary>Las señales que faltan consumir para retomar a esa organización. La que deja cada webhook no nombra a ninguna.</summary>
    private static async Task<IReadOnlyList<(DrainWhatsAppInbound Message, DateTime? DeliveryAtUtc)>> SignalsAsync(
        FlowRetirementWorld world, ConnectedOrganization organization) =>
        [.. (await world.PendingAsync<DrainWhatsAppInbound>(Contract)).Where(signal => signal.Message.ReactivatedOrganizationId == organization.Id)];

    private static async Task<(DateTime? ResumeUntilUtc, DateTime? DeliveryAtUtc)[]> SignalTimesAsync(
        FlowRetirementWorld world, ConnectedOrganization organization) =>
        [.. (await SignalsAsync(world, organization)).Select(signal => (signal.Message.ResumeUntilUtc, signal.DeliveryAtUtc))];

    /// <summary>Lo que escribió la otra parte, como lo ve la organización en sus chats.</summary>
    private static async Task<string?[]> TextsAsync(FlowRetirementWorld world, ConnectedOrganization organization)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organization.Id);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.Direction == WhatsAppMessageDirection.Inbound && message.Kind == WhatsAppChatMessageKind.Text)
            .OrderBy(message => message.CreatedAtUtc).Select(message => message.Text).ToArrayAsync(Ct);
    }

    private static async Task<WhatsAppChatMessageStatus?> StatusAsync(FlowRetirementWorld world, ConnectedOrganization organization, Guid messageId)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organization.Id);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.Id == messageId).Select(message => (WhatsAppChatMessageStatus?)message.Status).SingleAsync(Ct);
    }

    /// <summary>Los mensajes de una misma persona se procesaron en el orden en que los mandó.</summary>
    private static void AssertEnteredInOrder(IReadOnlyCollection<WhatsAppMessage> entries, object[] sent)
    {
        var processed = sent.Select(message => JsonSerializer.SerializeToElement(message).GetProperty("id").GetString())
            .Select(wamid => entries.Single(entry => entry.Wamid == wamid).ProcessedAtUtc!.Value).ToArray();
        Assert.Equal(processed.Order(), processed);
    }

    private static Task ReceiveAsync(FlowRetirementWorld world, ConnectedOrganization organization, params object[] messages) =>
        ReceiveAsync(world.Host, organization, messages);

    /// <summary>Un aviso firmado de Meta con esos mensajes, que siempre recibe 200.</summary>
    private static async Task ReceiveAsync(WebApplicationFactory<Program> host, ConnectedOrganization organization, params object[] messages)
    {
        var body = JsonSerializer.Serialize(new
        {
            @object = "whatsapp_business_account",
            entry = new[] { new { id = organization.Channel.WabaId, changes = new[] { new { field = "messages", value = new
            {
                messaging_product = "whatsapp",
                metadata = new { display_phone_number = "5491100000000", phone_number_id = organization.Channel.PhoneNumberId },
                messages,
            } } } } },
        });
        using var client = WhatsAppAttentionJourney.Client(host);
        using var received = await WhatsAppAttentionJourney.WebhookAsync(client, body, Ct);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
    }

    private static object Text(string from, string text, int secondsAgo) =>
        new { from = from.TrimStart('+'), id = NewWamid(), timestamp = At(secondsAgo), type = "text", text = new { body = text } };

    private static object Button(string from, string title) => new
    {
        from = from.TrimStart('+'),
        id = NewWamid(),
        timestamp = At(5),
        type = "interactive",
        interactive = new { type = "button_reply", button_reply = new { id = BotButtons.Option(Guid.NewGuid()), title } },
    };

    private static object FormReply(FlowRetirementWorld.Send send) => new
    {
        from = send.Phone.Value.TrimStart('+'),
        id = NewWamid(),
        timestamp = At(5),
        type = "interactive",
        interactive = new
        {
            type = "nfm_reply",
            nfm_reply = new { name = "flow", body = "Sent", response_json = JsonSerializer.Serialize(new { flow_token = send.FlowToken }) },
        },
    };

    private static string NewWamid() => "wamid.pausa." + Guid.NewGuid().ToString("N");

    private static string At(int secondsAgo) => new DateTimeOffset(UtcNow.AddSeconds(-secondsAgo)).ToUnixTimeSeconds()
        .ToString(CultureInfo.InvariantCulture);

    private static string NewPhone() => WhatsAppAttentionJourney.NewPhone();

    /// <summary>Un mensaje que la organización ya mandó y Meta aceptó, todavía sin noticias de su entrega.</summary>
    private static async Task<(Guid MessageId, string Wamid)> SentAsync(FlowRetirementWorld world, ConnectedOrganization organization)
    {
        var (phone, outboxId, wamid) = (PhoneNumber.Create(NewPhone()).Value, Guid.CreateVersion7(), NewWamid());
        var sentAtUtc = UtcNow.AddMinutes(-1);
        var messageId = Guid.Empty;
        await world.SaveAsync(organization.Id, (services, _) =>
        {
            var customer = WhatsAppCustomer.Create(phone, sentAtUtc);
            var chat = WhatsAppChat.ForCustomer(organization.Channel.Id, phone, customer.Id, sentAtUtc);
            var message = WhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, organization.OwnerId, "Dueña", "Ya sale", outboxId, null, sentAtUtc);
            messageId = message.Id;
            services.GetRequiredService<ApplicationDbContext>().AddRange(customer, chat, message);
            return Task.CompletedTask;
        });
        await world.SaveAsync(null, (services, _) =>
        {
            var accepted = WhatsAppMessage.Create(organization.Channel.PhoneNumberId, wamid, "accepted", WhatsAppMessageDirection.Outbound,
                WhatsAppMessageKind.Text, WhatsAppMessageStatus.Sent, sentAtUtc, sentAtUtc, outboxMessageId: outboxId, channelId: organization.Channel.Id);
            accepted.MarkOutboundAccepted(sentAtUtc);
            services.GetRequiredService<ApplicationDbContext>().Add(accepted);
            return Task.CompletedTask;
        });
        return (messageId, wamid);
    }

    /// <summary>Una cola larga, como la que deja una difusión: varias personas que escriben y muchos avisos de entrega.</summary>
    private static Task SeedAsync(FlowRetirementWorld world, ConnectedOrganization organization, int people, int textsEach, int statuses) =>
        world.SaveAsync(null, (services, _) =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var receivedAtUtc = UtcNow.AddMinutes(-1);
            for (var person = 0; person < people; person++)
            {
                var contact = WhatsAppContact.Create(PhoneNumber.Create(NewPhone()).Value, receivedAtUtc);
                db.Add(contact);
                for (var text = 0; text < textsEach; text++)
                    db.Add(WhatsAppMessage.Create(organization.Channel.PhoneNumberId, $"{contact.Id:N}:{text}", WhatsAppMessage.InboundEventType,
                        WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, receivedAtUtc.AddSeconds(text),
                        receivedAtUtc.AddSeconds(text), contact.Id, channelId: organization.Channel.Id));
            }

            for (var status = 0; status < statuses; status++)
                db.Add(WhatsAppMessage.DeliveryStatus(organization.Channel.PhoneNumberId, NewWamid(), Guid.CreateVersion7(), organization.Channel.Id,
                    WhatsAppMessageStatus.Delivered, receivedAtUtc, receivedAtUtc));
            return Task.CompletedTask;
        });

    private static async Task<WhatsAppInboundClaim> ClaimAsync(FlowRetirementWorld world)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        return Assert.IsType<WhatsAppInboundClaim>((await scope.ServiceProvider.GetRequiredService<IWhatsAppInboundService>().ClaimAsync(Ct)).Value);
    }

    private static async Task<Result> ProcessAsync(FlowRetirementWorld world, WhatsAppInboundClaim claim)
    {
        await using var scope = world.Host.Services.CreateAsyncScope();
        using var organization = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(claim.OrganizationId!.Value);
        return await scope.ServiceProvider.GetRequiredService<IWhatsAppInboundService>().ProcessAsync(claim, Ct);
    }

    /// <summary>La misma señal, otra vez.</summary>
    private static async Task DrainAsync(WebApplicationFactory<Program> host, DrainWhatsAppInbound signal)
    {
        await using var scope = host.Services.CreateAsyncScope();
        try
        {
            Assert.True((await scope.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<DrainWhatsAppInbound>>().ConsumeAsync(signal, Ct)).IsSuccess);
        }
        catch (InvalidOperationException error) when (error.Message == "WhatsApp inbound work is still locked.")
        {
            // La otra copia tiene tomada la última entrada: el transporte devolvería la señal.
        }
    }

    /// <summary>
    /// La copia sin transporte prepara una sola vuelta. Si cruza el vencimiento al drenar, vuelve a reclamar lo mismo y
    /// quedan las señales de ambas vueltas sin consumir. PostgreSQL y RabbitMQ conservan sus propios relojes.
    /// </summary>
    private sealed class RoundClock(TimeProvider? wall = null) : TimeProvider
    {
        private DateTimeOffset? _instant;
        private TimeSpan _offset;

        public override DateTimeOffset GetUtcNow() => _instant ?? (wall ?? System).GetUtcNow() + _offset;

        public void Install(IWebHostBuilder builder) =>
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(this)));

        public void StartRound(TimeSpan wait)
        {
            var now = GetUtcNow();
            _instant = now.AddTicks(wait.Ticks - now.Ticks % wait.Ticks);
        }

        public void Freeze(TimeSpan ahead)
        {
            var now = GetUtcNow() + ahead;
            _instant = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        }

        public void Resume()
        {
            if (_instant is not { } instant) return;
            // Seguir desde la vuelta fijada, sin retroceder a la hora de pared.
            _offset = instant - (wall ?? System).GetUtcNow();
            _instant = null;
        }
    }

    /// <summary>Corre después de lo que escribe la entrada en la organización, dentro de su misma transacción.</summary>
    private sealed class HalfwayConsumer : IWhatsAppInboundConsumer
    {
        public Action? Consuming { get; set; }
        public Action<string>? Observed { get; init; }

        public void Install(IWebHostBuilder builder) =>
            builder.ConfigureTestServices(services => services.AddSingleton<IWhatsAppInboundConsumer>(this));

        public Task ConsumeAsync(WhatsAppInboundContext context, CancellationToken ct)
        {
            Observed?.Invoke(context.Message.Wamid);
            Consuming?.Invoke();
            return Task.CompletedTask;
        }
    }
}
