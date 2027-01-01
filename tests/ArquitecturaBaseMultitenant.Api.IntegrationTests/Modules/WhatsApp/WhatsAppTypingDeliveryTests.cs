using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.AssistantConversationAgentTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Dos aplicaciones sobre la misma base, con reloj y transportes controlados para observar la entrega efectiva.</summary>
public sealed class WhatsAppTypingDeliveryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Delivery_respects_expiry_and_a_single_inference_and_send_across_hosts(bool expired, bool signalFails)
    {
        var clock = new DeliveryClock();
        var probe = new ProviderProbe();
        using var indicator = new Indicator(signalFails);
        var deliveries = new ConcurrentQueue<string>();
        await using var session = await AssistantTurnTestSession.CreateAsync(workerEnabled: false);
        await using var graph = WhatsAppAttentionJourney.Host(session.Factory, new FakeGraph());
        await using var first = Replica();
        await using var second = Replica();
        Assert.NotSame(first.Services, second.Services);
        using var owner = WhatsAppAttentionJourney.Client(first);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(session.Factory, first, owner, Ct);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(first.Services, tenantId);
        var model = await ScheduledModelAsync(first.Services);
        foreach (var replica in new[] { first, second })
            replica.Services.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = model;
        await ConfigureAgentAsync(first.Services, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);

        await using var scope = first.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var settings = (await attention.GetAsync(Ct)).Value;
        var saved = await attention.SaveAsync(settings with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, settings.Customers.Version),
        }, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        using var visitor = WhatsAppAttentionJourney.Client(first);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(first, visitor, number, phone, "¿Qué horario tienen?", Ct, clock.GetUtcNow());
        var chats = db.Set<WhatsAppChat>().AsNoTracking().Where(row => row.WaId == phone);
        var chat = await chats.SingleAsync(Ct);
        var due = Assert.IsType<DateTime>(chat.TurnDueAtUtc);
        var message = Assert.IsType<Guid>(chat.AssistantBurstMessageId);
        var work = new OrganizationTurnItem(chat.Id, 0) { Version = message, VersionAtUtc = due };
        var history = db.Set<WhatsAppChatMessage>().AsNoTracking().Where(row => row.ChatId == chat.Id);
        var inbound = await history.SingleAsync(row => row.Id == message, Ct);
        var outgoing = history.Where(row => row.Direction == WhatsAppMessageDirection.Outbound);
        Assert.False(await outgoing.AnyAsync(Ct));
        var ends = Assert.IsType<DateTime>(chat.WindowOpenUntilUtc);
        clock.MoveTo(new DateTimeOffset((expired ? ends : due).AddSeconds(1)));
        Assert.Equal(!expired, chat.IsWindowOpen(clock.GetUtcNow().UtcDateTime));

        if (expired)
        {
            probe.Release.TrySetResult();
            Assert.Equal(OrganizationTurnItemOutcome.Done, await ProcessAsync(first));
            Assert.Empty(probe.Contexts);
            Assert.Empty(indicator.Permissions);
            Assert.Empty(indicator.Attempts);
            Assert.False(await outgoing.AnyAsync(Ct));
            Assert.Empty(deliveries);
            Assert.Null((await chats.SingleAsync(Ct)).AssistantBurstMessageId);
            return;
        }

        // La segunda copia entra después del inicio y antes de que el proveedor entregue la propuesta.
        var pending = ProcessAsync(first);
        try
        {
            await indicator.Started.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
            Assert.Equal(OrganizationTurnItemOutcome.RetryLater, await ProcessAsync(second));
            Assert.Single(probe.Contexts);
            Assert.False(await outgoing.AnyAsync(Ct));
            Assert.Empty(deliveries);
        }
        finally
        {
            probe.Release.TrySetResult();
            Assert.Equal(OrganizationTurnItemOutcome.Done, await pending);
        }

        Assert.Equal(OrganizationTurnItemOutcome.Done, await ProcessAsync(second));
        var reply = await outgoing.SingleAsync(Ct);
        var outboxId = Assert.IsType<Guid>(reply.OutboxMessageId);
        await WhatsAppFormSendTests.DrainOutboxAsync(second.Services);
        await WhatsAppFormSendTests.DrainOutboxAsync(first.Services);
        Assert.Equal(OutboxStatus.Sent, await db.Set<OutboxMessage>().Where(row => row.Id == outboxId).Select(row => row.Status).SingleAsync(Ct));
        Assert.Equal(phone.TrimStart('+'), Assert.Single(deliveries).TrimStart('+'));
        Assert.Single(probe.Contexts);
        var expected = new WhatsAppTypingTarget(tenantId, chat.ChannelId, chat.Id, message, inbound.Wamid!);
        Assert.Equal(expected, Assert.Single(indicator.Permissions));
        Assert.Equal(expected, Assert.Single(indicator.Attempts));
        Assert.Equal(signalFails ? 0 : 1, indicator.Stops);
        Assert.Null((await chats.SingleAsync(Ct)).AssistantBurstMessageId);

        async Task<OrganizationTurnItemOutcome> ProcessAsync(WebApplicationFactory<Program> replica)
        {
            await using var copy = replica.Services.CreateAsyncScope();
            using var organization = copy.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var worker = copy.ServiceProvider.GetRequiredService<IWhatsAppAssistantTurnService>();
            return await worker.ProcessAsync(new RunWhatsAppAssistantTurns(tenantId), work, Ct);
        }

        WebApplicationFactory<Program> Replica() => graph.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Assistant:Platform:ApiKey", "isolated-turn-provider-key");
            builder.UseSetting("Assistant:TurnWorkerEnabled", "false");
            builder.ConfigureTestServices(collection =>
            {
                collection.RemoveAll<TimeProvider>();
                collection.AddSingleton<TimeProvider>(clock);
                collection.RemoveAll<IAssistantChannelProvider>();
                collection.AddSingleton(probe);
                collection.AddScoped<IAssistantChannelProvider, FakeChannelProvider>();
                collection.AddSingleton<IWhatsAppTypingSignal>(indicator);
                collection.AddScoped<IConversationPreparation, WhatsAppTypingWriter>();
                collection.AddHttpClient<WhatsAppCloudClient>().ConfigurePrimaryHttpMessageHandler(() => new Transport(deliveries));
            });
        });
    }

    // El registro necesita que el tiempo avance. Solo desplazamos el reloj una vez recibida la consulta.
    private sealed class DeliveryClock : TimeProvider
    {
        private long _offset;
        public override DateTimeOffset GetUtcNow() => System.GetUtcNow().AddTicks(Interlocked.Read(ref _offset));
        public void MoveTo(DateTimeOffset instant) => Interlocked.Exchange(ref _offset, (instant - System.GetUtcNow()).Ticks);
    }

    private sealed class Indicator(bool fail) : IWhatsAppTypingSignal, IDisposable
    {
        private readonly CancellationTokenSource _read = new();
        public ConcurrentQueue<WhatsAppTypingTarget> Permissions { get; } = new();
        public ConcurrentQueue<WhatsAppTypingTarget> Attempts { get; } = new();
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Stops { get; private set; }

        public WhatsAppTypingPermission Authorize(WhatsAppTypingTarget target)
        {
            Permissions.Enqueue(target);
            return new(target, _read.Token);
        }

        public IDisposable Start(WhatsAppTypingPermission permit)
        {
            Attempts.Enqueue(permit.Target);
            Started.TrySetResult();
            if (fail) throw new HttpRequestException();
            return new Lifetime(this);
        }

        public void Dispose() => _read.Dispose();

        private sealed class Lifetime(Indicator owner) : IDisposable
        {
            public void Dispose() => owner.Stops++;
        }
    }

    private sealed class Transport(ConcurrentQueue<string> deliveries) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            deliveries.Enqueue(body.RootElement.GetProperty("to").GetString()!);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"messages\":[{\"id\":\"wamid.fake." + Guid.NewGuid().ToString("N") + "\"}]}"),
            };
        }
    }
}
