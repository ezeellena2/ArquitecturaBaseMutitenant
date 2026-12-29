using System.Net;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.AssistantConversationAgentTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>Conecta la entrada, el consumidor del canal y el agente real, con dobles de los dos proveedores externos.</summary>
public sealed class WhatsAppMixedOfferTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    public enum Scenario { Unpublish, RevokeIgnore, Offer, Human, MixedHumanRecovery, RevokeHandoff }

    [Theory]
    [InlineData(Scenario.Unpublish)]
    [InlineData(Scenario.RevokeIgnore)]
    [InlineData(Scenario.Offer)]
    [InlineData(Scenario.Human)]
    [InlineData(Scenario.MixedHumanRecovery)]
    [InlineData(Scenario.RevokeHandoff)]
    public async Task One_call_survives_recovery_and_only_an_explicit_request_hands_off(Scenario scenario)
    {
        var probe = new ProviderProbe();
        probe.Release.TrySetResult();
        var cloud = new WhatsAppFormSendTests.CapturingCloudHandler();
        await using var session = await AssistantTurnTestSession.CreateAsync(workerEnabled: false);
        await using var graph = WhatsAppFormSendTests.CreateHost(session.Factory, new FakeGraph(),
            new WhatsAppFormSendTests.PublishingFakeFlowClient(), cloud: cloud);
        var checkpoint = new Checkpoint();
        await using var host = graph.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Assistant:Platform:ApiKey", "isolated-turn-provider-key");
            builder.UseSetting("Assistant:TurnWorkerEnabled", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAssistantChannelProvider>();
                services.AddSingleton(probe);
                services.AddScoped<IAssistantChannelProvider, FakeChannelProvider>();
                services.AddScoped<ConversationAgentService>();
                services.AddScoped<IConversationAgent>(sp => new ObservedAgent(sp.GetRequiredService<ConversationAgentService>(), checkpoint));
            });
        });
        using var owner = WhatsAppAttentionJourney.Client(host);
        var (_, tenantId) = await WhatsAppAttentionJourney.OrganizationAsync(session.Factory, host, owner, Ct);
        var root = host.Services;
        await FormsTestData.EnableAsync(session.Factory, tenantId);
        await WhatsAppAssistantTurnTests.EnableAssistantAsync(root, tenantId);
        root.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = await ScheduledModelAsync(root);
        await ConfigureAgentAsync(root, tenantId);
        var number = WhatsAppAttentionJourney.NewNumberId();
        using var connected = await WhatsAppAttentionJourney.ConnectAsync(owner, number, Ct);
        Assert.Equal(HttpStatusCode.Created, connected.StatusCode);
        var form = await WhatsAppFormSendTests.CreateAndPublishFormAsync(owner, root, "Gastos", "GAS", "Customers", null);
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var changed = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            var definition = await db.Set<FormDefinition>().SingleAsync(row => row.Id == form.FormId, token);
            return definition.SetOfferWhen("Cuando pida cargar gastos");
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(changed.IsSuccess);
        var attention = services.GetRequiredService<IWhatsAppAttentionService>();
        var settings = (await attention.GetAsync(Ct)).Value;
        var saved = await attention.SaveAsync(settings with
        {
            Customers = new(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Never, null, settings.Customers.Version),
        }, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
        var offer = $$"""{"kind":"OfferForm","definitionId":"{{form.FormId}}"}""";
        probe.Response = scenario switch
        {
            Scenario.Offer => $$"""{"actions":[{{offer}}]}""",
            Scenario.Human => """{"actions":[{"kind":"Handoff"}]}""",
            _ => $$"""{"actions":[{{offer}},{"kind":"AnswerFromKnowledge","reply":"Hola"}]}""",
        };
        using var visitor = WhatsAppAttentionJourney.Client(host);
        var phone = WhatsAppAttentionJourney.NewPhone();
        var human = scenario is Scenario.Human or Scenario.MixedHumanRecovery;
        var input = human || scenario == Scenario.RevokeHandoff ? "Quiero cargar gastos y hablar con una persona" : "Hola, quiero cargar gastos";
        await WhatsAppAttentionJourney.ReceiveAsync(host, visitor, number, phone, input, Ct);
        var first = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.WaId == phone, Ct);
        var queued = new RunWhatsAppAssistantTurn(tenantId, first.Id, Assert.IsType<Guid>(first.AssistantBurstMessageId),
            Assert.IsType<DateTime>(first.TurnDueAtUtc));
        var sentBefore = await OutgoingAsync();

        if (scenario is Scenario.Unpublish or Scenario.MixedHumanRecovery)
        {
            checkpoint.AfterSettlement = () => throw new InterruptedException();
            await Assert.ThrowsAsync<InterruptedException>(ConsumeAsync);
        }
        if (scenario == Scenario.Unpublish)
        {
            using var deactivation = await owner.PostAsync($"{FormsTestData.Forms}/{form.FormId}/deactivation", null, Ct);
            Assert.Equal(HttpStatusCode.OK, deactivation.StatusCode);
        }
        if (scenario is Scenario.RevokeIgnore or Scenario.RevokeHandoff)
            checkpoint.AfterSettlement = () => RevokeAsync(root, tenantId,
                scenario == Scenario.RevokeIgnore ? ConversationActionKind.Ignore : ConversationActionKind.Handoff);
        await ConsumeAsync();
        await ConsumeAsync();

        Assert.Equal(input, Assert.Single(Assert.Single(probe.Contexts).Messages));
        Assert.Equal(form.FormId, Assert.Single(checkpoint.Turns[0].Candidates).DefinitionId);
        Assert.Contains(checkpoint.Turns[0].AllowedActions, action => action.Kind == ConversationActionKind.Ignore);
        if (scenario == Scenario.RevokeHandoff)
            Assert.Contains(checkpoint.Turns[0].AllowedActions, action => action.Kind == ConversationActionKind.Handoff);
        if (scenario == Scenario.Unpublish) Assert.Empty(checkpoint.Turns[1].Candidates);
        var chat = await db.Set<WhatsAppChat>().AsNoTracking().SingleAsync(row => row.Id == first.Id, Ct);
        Assert.Null(chat.AssistantBurstMessageId);
        var actions = await db.Set<WhatsAppAssistantAction>().AsNoTracking().Where(row => row.ChatId == first.Id).ToListAsync(Ct);
        Assert.Equal(human ? WhatsAppAttentionMode.Person : WhatsAppAttentionMode.Assistant, chat.AttentionMode);
        if (human)
        {
            Assert.Equal(WhatsAppNeedsPersonReason.RequestedPerson, chat.NeedsPersonReason);
            var handoff = Assert.Single(actions);
            Assert.Equal("Handoff", handoff.Kind);
            Assert.Null(handoff.DefinitionId);
            Assert.Null(handoff.CaseId);
            Assert.Equal(queued.MessageId, handoff.TurnId);
        }
        else
        {
            Assert.Null(chat.NeedsPersonAtUtc);
            Assert.Equal(sentBefore + (scenario == Scenario.Offer ? 1 : 0), await OutgoingAsync());
            if (scenario == Scenario.Offer) Assert.Equal(form.FormId, Assert.Single(actions).DefinitionId);
            else Assert.Empty(actions);
        }
        await WhatsAppFormSendTests.DrainOutboxAsync(root);
        Assert.Equal(scenario == Scenario.Offer ? 1 : 0, cloud.OfferCount);

        Task<int> OutgoingAsync() => db.Set<WhatsAppChatMessage>().CountAsync(row => row.ChatId == first.Id && row.OutboxMessageId != null, Ct);

        async Task ConsumeAsync()
        {
            await using var copy = root.CreateAsyncScope();
            using var organization = copy.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
            var worker = copy.ServiceProvider.GetRequiredService<IQueuedMessageConsumer<RunWhatsAppAssistantTurn>>();
            var result = await worker.ConsumeAsync(queued, Ct);
            Assert.True(result.IsSuccess, result.Error.Code);
        }
    }

    private static async Task RevokeAsync(IServiceProvider root, Guid tenantId, ConversationActionKind revoked)
    {
        await using var scope = root.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var reader = services.GetRequiredService<IConversationAgentReader>();
        var config = (await reader.GetAsync(Ct)).Value;
        var keep = revoked == ConversationActionKind.Ignore ? ConversationActionKind.Handoff : ConversationActionKind.Ignore;
        var limits = config.Limits.Customers with { AllowedActions = [keep, ConversationActionKind.OfferForm] };
        var result = await services.GetRequiredService<IConversationAgentSettings>()
            .SaveAsync(config with { Limits = config.Limits with { Customers = limits } }, Ct);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.DoesNotContain(revoked, (await reader.GetRuntimeAsync(Ct)).Value.Limits.Customers.AllowedActions!);
    }

    private sealed class InterruptedException : Exception;

    private sealed class Checkpoint
    {
        internal List<ConversationTurn> Turns { get; } = [];
        internal Func<Task>? AfterSettlement { get; set; }
    }

    private sealed class ObservedAgent(IConversationAgent inner, Checkpoint checkpoint) : IConversationAgent
    {
        public async Task<Result<ConversationProposal>> ProposeAsync(ConversationTurn turn, CancellationToken ct)
        {
            checkpoint.Turns.Add(turn);
            var result = await inner.ProposeAsync(turn, ct);
            if (checkpoint.AfterSettlement is { } after)
            {
                checkpoint.AfterSettlement = null;
                await after();
            }
            return result;
        }

        public Task<Result<string>> SuggestReplyAsync(ConversationTurn turn, CancellationToken ct) => inner.SuggestReplyAsync(turn, ct);
    }
}
