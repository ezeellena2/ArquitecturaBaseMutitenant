using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.AssistantConversationAgentTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Ráfaga y liquidación reales con transportes simulados y sin red externa.</summary>
public sealed class WhatsAppTypingTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("reply")]
    [InlineData("error")]
    [InlineData("take")]
    [InlineData("lost")]
    [InlineData("no-read")]
    [InlineData("other-message")]
    [InlineData("immediate")]
    [InlineData("offline")]
    public async Task Only_an_admitted_pending_reply_with_read_permission_may_signal_once(string scenario)
    {
        var probe = new ProviderProbe();
        if (scenario == "immediate") probe.Release.TrySetResult();
        if (scenario == "error") probe.FailureCode = AssistantErrors.ProviderUnavailableCode;
        using var signal = new Signal(scenario);
        await using var session = await AssistantTurnTestSession.CreateAsync(workerEnabled: false);
        await using var graph = WhatsAppFormSendTests.CreateHost(session.Factory, new FakeGraph(),
            new WhatsAppFormSendTests.PublishingFakeFlowClient(), cloud: new WhatsAppFormSendTests.CapturingCloudHandler());
        await using var host = graph.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Assistant:Platform:ApiKey", "isolated-turn-provider-key");
            builder.UseSetting("Assistant:TurnWorkerEnabled", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAssistantChannelProvider>();
                services.AddSingleton(probe);
                services.AddScoped<IAssistantChannelProvider, FakeChannelProvider>();
                services.AddSingleton<IWhatsAppTypingSignal>(signal);
                services.AddScoped<IConversationPreparation, WhatsAppTypingWriter>();
            });
        });
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(session.Factory, host, owner, Ct);
        var root = host.Services;
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(root, tenantId);
        root.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = await ScheduledModelAsync(root);
        await ConfigureAgentAsync(root, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        await using var scope = root.CreateAsyncScope();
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
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, "¿Qué horario tienen?", Ct);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);
        var queued = new RunWhatsAppAssistantTurn(tenantId, chat.Id, Assert.IsType<Guid>(chat.AssistantBurstMessageId),
            Assert.IsType<DateTime>(chat.TurnDueAtUtc));
        var history = db.Set<WhatsAppChatMessage>().AsNoTracking().Where(row => row.ChatId == chat.Id);
        var message = await history.SingleAsync(row => row.Id == queued.MessageId, Ct);
        signal.Expected = new(tenantId, chat.ChannelId, chat.Id, message.Id, message.Wamid!);
        var before = await history.CountAsync(Ct);
        var visible = scenario is "reply" or "take" or "lost" or "error";
        Assert.Equal(0, signal.Starts);
        var running = ConsumeAsync();
        try
        {
            await probe.FirstStarted.Task.WaitAsync(TimeSpan.FromSeconds(15), Ct);
            if (scenario != "immediate")
            {
                await signal.Observed.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
                Assert.Equal(visible, signal.Active);
                Assert.Equal(before, await history.CountAsync(Ct));
                Assert.Single(probe.Contexts);
                if (scenario == "take")
                {
                    using var taken = await owner.PostAsync($"/api/organization/whatsapp/customers/conversations/{chat.Id}/take", null, Ct);
                    Assert.Equal(HttpStatusCode.OK, taken.StatusCode);
                }
                if (scenario is "take" or "lost")
                {
                    signal.Withdraw();
                    Assert.False(signal.Active);
                    Assert.True(signal.AtProvider);
                }
            }
        }
        finally
        {
            probe.Release.TrySetResult();
            await running;
        }
        Assert.False(signal.Active);
        Assert.Equal(visible ? 1 : 0, signal.Starts);
        Assert.Equal(signal.Starts, signal.Stops);
        if (scenario == "reply") signal.Answer();
        if (visible && scenario != "reply")
        {
            signal.Clock.Advance(TimeSpan.FromSeconds(24));
            Assert.True(signal.AtProvider);
            signal.Clock.Advance(TimeSpan.FromSeconds(1));
        }
        Assert.False(signal.AtProvider);
        await ConsumeAsync();
        Assert.Single(probe.Contexts);
        Assert.Equal(visible ? 1 : 0, signal.Starts);
        Assert.Equal(0, signal.WrongTarget);
        if (scenario == "take") Assert.False(await history.AnyAsync(row => row.OutboxMessageId != null, Ct));

        async Task ConsumeAsync()
        {
            await using var copy = root.CreateAsyncScope();
            using var organization = copy.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var worker = copy.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
            var result = await worker.ConsumeAsync(queued, Ct);
            Assert.True(result.IsSuccess, result.Error.Code);
        }
    }

    private sealed class Signal(string scenario) : IWhatsAppTypingSignal, IDisposable
    {
        private readonly CancellationTokenSource _withdrawn = new();
        private DateTimeOffset? _sent;
        public FakeTimeProvider Clock { get; } = new();
        public TaskCompletionSource Observed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public WhatsAppTypingTarget? Expected { get; set; }
        public int Starts { get; private set; }
        public int Stops { get; private set; }
        public int WrongTarget { get; private set; }
        public bool Active => Starts > Stops;
        public bool AtProvider => _sent is { } sent && Clock.GetUtcNow() < sent.AddSeconds(25);
        public void Withdraw() => _withdrawn.Cancel();
        public void Answer() => _sent = null;
        public void Dispose() => _withdrawn.Dispose();

        public WhatsAppTypingPermission? Authorize(WhatsAppTypingTarget target)
        {
            if (target != Expected) WrongTarget++;
            if (scenario is "no-read" or "other-message")
            {
                Observed.TrySetResult();
                return scenario == "no-read" ? null : new(target with { MessageId = Guid.NewGuid() }, _withdrawn.Token);
            }
            return new(target, _withdrawn.Token);
        }

        public IDisposable Start(WhatsAppTypingPermission permit)
        {
            permit.Withdrawn.ThrowIfCancellationRequested();
            if (permit.Target != Expected) WrongTarget++;
            if (scenario == "offline")
            {
                Observed.TrySetResult();
                throw new HttpRequestException();
            }
            Starts++;
            _sent = Clock.GetUtcNow();
            Observed.TrySetResult();
            return new Local(this);
        }

        private sealed class Local(Signal owner) : IDisposable
        {
            public void Dispose() => owner.Stops++;
        }
    }
}
