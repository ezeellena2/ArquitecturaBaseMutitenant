using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed class AssistantConversationAgentTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    internal static Task<AssistantTurnTestSession> ChannelSessionAsync(ProviderProbe probe) =>
        AssistantTurnTestSession.CreateAsync("business", workerEnabled: false, configure: builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAssistantChannelProvider>();
                services.AddSingleton(probe);
                services.AddScoped<IAssistantChannelProvider, FakeChannelProvider>();
            }));

    [Fact]
    public async Task A_price_without_a_source_is_not_proposed_or_replayed_even_if_the_provider_reports_no_gap()
    {
        var probe = new ProviderProbe();
        probe.Release.TrySetResult();
        await using var session = await ChannelSessionAsync(probe);
        var host = session.Host.Services;
        var tenantId = session.TenantId!.Value;
        host.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = await ScheduledModelAsync(host);
        await ConfigureAgentAsync(host, tenantId);
        var original = CreateTurn(host, Guid.CreateVersion7(), "¿Precio de la visita?");
        var input = Assert.Single(original.Messages);
        var turn = original with { TurnId = input.Id, BurstDueAtUtc = input.AtUtc };
        probe.Response = """{"actions":[{"kind":"AnswerFromKnowledge","reply":"Es gratis"}]}""";
        var first = await ProposeAsync(host, tenantId, turn);
        var replay = await ProposeAsync(host, tenantId, turn);
        Assert.Single(probe.Contexts);
        foreach (var proposal in new[] { first, replay })
        {
            Assert.Equal(Error.None, proposal.Error);
            var answer = Assert.Single(proposal.Value.Actions);
            Assert.Equal(ConversationActionKind.AnswerFromKnowledge, answer.Kind);
            Assert.Equal("No tengo ese dato confirmado. Podés darme más detalles o hacer otra pregunta.", answer.Reply);
        }
    }

    [Fact]
    public async Task Special_hours_for_today_survive_recovery_without_another_provider_call()
    {
        var probe = new ProviderProbe();
        probe.Release.TrySetResult();
        await using var session = await ChannelSessionAsync(probe);
        var host = session.Host.Services;
        var tenantId = session.TenantId!.Value;
        host.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = await ScheduledModelAsync(host);
        var original = CreateTurn(host, Guid.CreateVersion7(), "¿Qué horario tienen hoy?");
        var input = Assert.Single(original.Messages);
        var turn = original with { TurnId = input.Id, BurstDueAtUtc = input.AtUtc };
        using var scope = host.CreateScope();
        var services = scope.ServiceProvider;
        var settings = services.GetRequiredService<ITenantAccessInitializer>();
        settings.SetFromAccess(tenantId, TenantKind.Business);
        var place = await services.GetRequiredService<AssistantChannelContextResolver>().ReadAsync(Ct);
        Assert.NotNull(place);
        var zones = services.GetRequiredService<ITimeZoneService>();
        var today = DateOnly.FromDateTime(zones.ConvertToLocal(input.AtUtc, place.TimeZoneId));
        var knowledge = HoursOn(today);
        await ConfigureAgentAsync(host, tenantId, knowledge);
        probe.Response = """{"actions":[{"kind":"AnswerFromKnowledge","reply":"14:00 – 18:00"}]}""";
        foreach (var proposal in new[] { await ProposeAsync(host, tenantId, turn), await ProposeAsync(host, tenantId, turn) })
        {
            Assert.Equal(Error.None, proposal.Error);
            Assert.Equal("14:00 – 18:00", Assert.Single(proposal.Value.Actions).Reply);
        }
        Assert.Single(probe.Contexts);
    }

    [Fact]
    public async Task Simulation_uses_the_local_day_for_todays_special_hours()
    {
        var probe = new ProviderProbe { Response = """{"actions":[{"kind":"AnswerFromKnowledge","reply":"14:00 – 18:00"}]}""" };
        probe.Release.TrySetResult();
        await using var session = await ChannelSessionAsync(probe);
        var actor = await AssistantExecutionActorTests.CaptureAsync(session.Client);
        var host = session.Host.Services;
        host.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = await ScheduledModelAsync(host);
        using var scope = host.CreateScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(session.TenantId!.Value, TenantKind.Business);

        // El mensaje ya cayó el miércoles en UTC, pero aún es martes para la organización de Buenos Aires.
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 30, 1, 0, 0, TimeSpan.Zero));
        var builder = ActivatorUtilities.CreateInstance<AssistantAgentSimulationBuilder>(services, clock);
        var simulation = new AssistantAgentSimulationRequester(new CapturedOperator(actor), builder,
            services.GetRequiredService<AssistantOperatorChannelRequester>(), services.GetRequiredService<ITimeZoneService>());
        var result = await simulation.SimulateAsync(AgentConfig(HoursOn(new DateOnly(2026, 12, 29))),
            new(["¿Qué horario tienen hoy?"], StructuredConversationInbox.Customers), Ct);

        Assert.Equal(Error.None, result.Error);
        Assert.Single(probe.Contexts);
        var preview = Assert.Single(result.Value.Actions).Preview;
        Assert.Equal(ConversationActionKind.AnswerFromKnowledge, preview.Kind);
        Assert.Equal("14:00 – 18:00", preview.Text);
    }

    private sealed class CapturedOperator(ExecutionActor actor) : IExecutionActorFactory
    {
        public Task<Result<ExecutionActor>> CaptureAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result.Success(actor));

        public Task<Result<ExecutionActor>> RevalidateAsync(ExecutionActor actor, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private static ConversationAgentKnowledge HoursOn(DateOnly today)
    {
        var regular = new ConversationKnowledgeDay(ConversationBusinessDayState.Open, [new("09:00", "13:00", false)]);
        var special = new ConversationKnowledgeSpecialDate(today, ConversationBusinessDayState.Open, [new("14:00", "18:00", false)]);
        return new ConversationAgentKnowledge(new("Taller", ""), new(ConversationBusinessLocationKind.Unknown, null, null, null),
            new(Enumerable.Repeat(regular, 7).ToArray(), [special]), null, null, []);
    }

    private static ConversationAgentConfig AgentConfig(ConversationAgentKnowledge? knowledge)
    {
        var defaults = new ConversationAgentInboxLimits(400, 20, 2, null);
        return new ConversationAgentConfig(new("Agente", "Perfil", "Breve", "Pruebas", "", "", ""), [], new(defaults, defaults), 0, knowledge, null);
    }

    [Fact]
    public async Task Three_channel_conversations_keep_their_context_and_only_charge_the_organizations_month()
    {
        var probe = new ProviderProbe();
        await using var session = await ChannelSessionAsync(probe);
        var tenantId = session.TenantId!.Value;
        var providerModel = await ScheduledModelAsync(session.Host.Services);
        session.Host.Services.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = providerModel;
        Assert.Equal(AssistantErrors.ChannelUnavailable.Code, (await CheckChatAsync(session.Host.Services, tenantId)).Error.Code);
        await ConfigureAgentAsync(session.Host.Services, tenantId);
        Assert.True((await CheckChatAsync(session.Host.Services, tenantId)).IsSuccess);
        Assert.Empty(probe.Contexts);
        var channelId = Guid.CreateVersion7();
        await ExpireBeforeProviderAsync(session.Host.Services, tenantId, CreateTurn(session.Host.Services, channelId, "Entrada vencida"));
        var turns = Enumerable.Range(1, 3).Select(i => CreateTurn(session.Host.Services, channelId, $"Contexto de conversación {i}")).ToArray();
        var input = Assert.Single(turns[2].Messages);
        var document = turns[1].Messages[0] with { Kind = ConversationInputKind.Document };
        turns[1] = turns[1] with { TurnId = document.Id, Messages = [document] };
        turns[2] = turns[2] with { TurnId = input.Id, BurstDueAtUtc = input.AtUtc };
        var pending = turns.Select(turn => ProposeAsync(session.Host.Services, tenantId, turn)).ToArray();
        try
        {
            await probe.AllStarted.Task.WaitAsync(TimeSpan.FromSeconds(20), Ct);
            var activeReplay = await ProposeAsync(session.Host.Services, tenantId, turns[0]);
            Assert.Equal(ConversationAgentErrors.RetryableCode, activeReplay.Error.Code);
        }
        finally { probe.Release.TrySetResult(); }
        var proposals = await Task.WhenAll(pending);
        Assert.All(proposals, proposal =>
            Assert.Equal(ConversationActionKind.AnswerFromKnowledge, Assert.Single(proposal.Value.Actions).Kind));

        Assert.Equal(3, probe.Contexts.Count);
        foreach (var turn in turns)
        {
            var marker = Assert.Single(turn.Messages).Text;
            var context = Assert.Single(probe.Contexts, item => item.Messages.Contains(marker, StringComparer.Ordinal));
            Assert.Equal([marker], context.Messages);
            Assert.Contains("Hora del pedido:", context.Time, StringComparison.Ordinal);
        }

        var resumed = await ProposeAsync(session.Host.Services, tenantId, turns[1]);
        Assert.True(resumed.IsSuccess, resumed.Error.Code);
        Assert.Equal("Respuesta corta", Assert.Single(resumed.Value.Actions).Reply);
        var different = await ProposeAsync(session.Host.Services, tenantId, turns[1] with { Messages = [document with { Text = "Otro" }] });
        Assert.Equal(ConversationAgentErrors.UncertainCode, different.Error.Code);
        var finishedReplay = await ProposeAsync(session.Host.Services, tenantId, turns[0]);
        Assert.Equal(ConversationAgentErrors.UncertainCode, finishedReplay.Error.Code);
        // Otro alcance retoma la ráfaga tras la liquidación y antes de escribir el chat.
        var recovered = await ProposeAsync(session.Host.Services, tenantId, turns[2]);
        Assert.True(recovered.IsSuccess, recovered.Error.Code);
        Assert.Equal("Respuesta corta", Assert.Single(recovered.Value.Actions).Reply);
        var stale = await ProposeAsync(session.Host.Services, tenantId, turns[2] with { BurstDueAtUtc = input.AtUtc.AddSeconds(1) });
        Assert.Equal(ConversationAgentErrors.UncertainCode, stale.Error.Code);
        var changed = await ProposeAsync(session.Host.Services, tenantId, turns[2] with { Messages = [input with { Text = "Otra entrada" }] });
        Assert.Equal(ConversationAgentErrors.UncertainCode, changed.Error.Code);
        await AssertReceiptIsolationAsync(session.Host.Services, tenantId, turns[2]);
        Assert.Equal(3, probe.Contexts.Count);
        using var scope = session.Host.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(3, await db.Set<AssistantFinancialOperation>().CountAsync(row => row.ScopeTenantId == tenantId
            && row.ChannelId == channelId && row.UserId == null && row.BudgetMonthId != null
            && row.State == AssistantFinancialState.Completed, Ct));
        Assert.False(await db.Set<AssistantPlatformKeyDailyQuota>().AnyAsync(row => row.OrganizationId == tenantId, Ct));
    }

    [Fact]
    public async Task A_greeting_preserves_the_request_and_a_mixed_offer_cannot_cause_a_handoff_or_a_second_call()
    {
        var probe = new ProviderProbe();
        await using var session = await ChannelSessionAsync(probe);
        var host = session.Host.Services;
        var tenantId = session.TenantId!.Value;
        host.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = await ScheduledModelAsync(host);
        await ConfigureAgentAsync(host, tenantId);
        var candidate = new StructuredFormOfferCandidate(Guid.NewGuid(), Guid.NewGuid(), "Gastos", "Cargar gastos", []);
        var channel = Guid.CreateVersion7();
        var offer = $$"""{"kind":"OfferForm","definitionId":"{{candidate.DefinitionId}}"}""";
        const string answer = """{"kind":"AnswerFromKnowledge","reply":"A las nueve"}""";
        const string mixedInput = "Hola, quiero cargar gastos y saber a qué hora abren";
        var mixed = $$"""{"actions":[{{answer}},{{offer}}]}""";
        var allowed = new ConversationAllowedAction[]
        {
            new(ConversationActionKind.OfferForm, ""), new(ConversationActionKind.AnswerFromKnowledge, ""),
            new(ConversationActionKind.Handoff, ""), new(ConversationActionKind.Ignore, ""),
        };
        var calls = 0;
        foreach (var (input, response, expected) in new[]
        {
            ("Hola, quiero cargar gastos", $$"""{"actions":[{{offer}}]}""", ConversationActionKind.OfferForm),
            ("Quiero cargar gastos, gracias", $$"""{"actions":[{{offer}}]}""", ConversationActionKind.OfferForm),
            ("Hola, ¿a qué hora abren?", $$"""{"actions":[{{answer}}]}""", ConversationActionKind.AnswerFromKnowledge),
            ("Quiero cargar gastos y hablar con una persona", """{"actions":[{"kind":"Handoff"}]}""", ConversationActionKind.Handoff),
            ("No hace falta responder", """{"actions":[{"kind":"Ignore"}]}""", ConversationActionKind.Ignore),
        })
        {
            var turn = Burst(input);
            probe.Response = response;
            var pending = ProposeAsync(host, tenantId, turn);
            if (calls == 0)
            {
                try
                {
                    await probe.FirstStarted.Task.WaitAsync(TimeSpan.FromSeconds(20), Ct);
                    var competing = await ProposeAsync(host, tenantId, turn);
                    Assert.Equal(ConversationAgentErrors.RetryableCode, competing.Error.Code);
                }
                finally { probe.Release.TrySetResult(); }
            }
            foreach (var result in new[] { await pending, await ProposeAsync(host, tenantId, turn) })
            {
                Assert.Equal(Error.None, result.Error);
                var action = Assert.Single(result.Value.Actions);
                Assert.Equal(expected, action.Kind);
                Assert.Equal(expected == ConversationActionKind.OfferForm ? candidate.DefinitionId : (Guid?)null, action.DefinitionId);
                if (expected == ConversationActionKind.Ignore) Assert.Null(action.Reply);
            }
            Assert.Equal(++calls, probe.Contexts.Count);
            Assert.Equal(input, Assert.Single(probe.Contexts.Last().Messages));
        }

        probe.Response = mixed;
        foreach (var turn in new[]
        {
            Burst("Quiero cargar gastos y hablar con una persona"),
            Burst("Hola, quiero cargar gastos"),
            Burst(mixedInput),
            Burst(mixedInput) with { AllowedActions = allowed[..^1] },
        })
        {
            var previousIds = await ResultIdsAsync();
            Assert.Equal(ConversationAgentErrors.NoActionCode, (await ProposeAsync(host, tenantId, turn)).Error.Code);
            var changed = turn with { AllowedActions = allowed[..^1], Candidates = [] };
            foreach (var replay in new[] { turn, changed })
                Assert.Equal(ConversationAgentErrors.NoActionCode, (await ProposeAsync(host, tenantId, replay)).Error.Code);
            var other = changed with { BurstDueAtUtc = turn.BurstDueAtUtc!.Value.AddTicks(1) };
            Assert.Equal(ConversationAgentErrors.UncertainCode, (await ProposeAsync(host, tenantId, other)).Error.Code);
            await AssertReceiptIsolationAsync(host, tenantId, turn);
            var ids = (await ResultIdsAsync()).Except(previousIds).ToArray();
            Assert.Equal(2, ids.Length);
            Assert.Contains(turn.TurnId, ids);
            await AssertPurgeAsync(ids);
            Assert.Equal(previousIds.Order(), (await ResultIdsAsync()).Order());
            Assert.Equal(ConversationAgentErrors.UncertainCode, (await ProposeAsync(host, tenantId, turn)).Error.Code);
            Assert.Equal(++calls, probe.Contexts.Count);
        }
        probe.Response = $$"""{"actions":[{{offer}}]}""";
        var genuine = Burst("Quiero cargar gastos");
        Assert.True((await ProposeAsync(host, tenantId, genuine)).IsSuccess);
        var stale = await ProposeAsync(host, tenantId, genuine with { Candidates = [] });
        Assert.Equal(ConversationAgentErrors.UncertainCode, stale.Error.Code);
        Assert.Equal(++calls, probe.Contexts.Count);
        Assert.Contains("Hola, quiero cargar gastos", probe.Instructions, StringComparison.Ordinal);
        Assert.Contains("OfferForm alone", probe.Instructions, StringComparison.Ordinal);
        Assert.Contains("Handoff takes priority", probe.Instructions, StringComparison.Ordinal);

        async Task<Guid[]> ResultIdsAsync()
        {
            await using var scope = host.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            return await services.GetRequiredService<ApplicationDbContext>().Set<AssistantDocumentWorkResult>()
                .Select(row => row.Id).ToArrayAsync(Ct);
        }

        async Task AssertPurgeAsync(Guid[] ids)
        {
            await using var scope = host.CreateAsyncScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var retention = services.GetRequiredService<IAssistantSnapshotRetentionRepository>();
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var deleted = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                Assert.Equal(0, await retention.PurgeExpiredAsync(ids, now, token));
                return Result.Success(await retention.PurgeExpiredAsync(ids, now.AddHours(25), token));
            }, CommitPolicy.OnSuccess, Ct);
            Assert.Equal(2, deleted.Value);
        }

        ConversationTurn Burst(string text)
        {
            var original = CreateTurn(host, channel, text);
            var message = Assert.Single(original.Messages);
            return original with { TurnId = message.Id, BurstDueAtUtc = message.AtUtc, Candidates = [candidate], AllowedActions = allowed };
        }
    }

    private static async Task AssertReceiptIsolationAsync(IServiceProvider provider, Guid tenantId, ConversationTurn turn)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var draft = await services.GetRequiredService<IConversationAgent>().SuggestReplyAsync(turn, Ct);
        Assert.Equal(ConversationAgentErrors.UncertainCode, draft.Error.Code);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var receipt = await db.Set<AssistantDocumentWorkResult>().SingleAsync(row => row.Id == turn.TurnId, Ct);
        Assert.InRange(receipt.ExpiresAtUtc, now.AddHours(23), now.AddHours(24));
        var config = await services.GetRequiredService<IChannelCapabilityReadOnlyScope>()
            .RunForChannelAsync<IConversationAgentReader, Result<ConversationAgentConfig>>(
                (reader, token) => reader.GetRuntimeAsync(turn.AgentId, token), Ct);
        var key = AssistantChannelProposalPolicy.RecoveryKey(turn, config.Value, false);
        var results = services.GetRequiredService<IAssistantDocumentWorkResultRepository>();
        Assert.Null(await results.FindAsync(turn.TurnId, now, Ct));
        Assert.NotNull(await results.FindAsync(turn.TurnId, now, Ct, key));
        Assert.Null(await results.FindAsync(turn.TurnId, receipt.ExpiresAtUtc, Ct, key));
    }

    [Fact]
    public async Task A_rule_proposal_uses_the_operators_channel_quota_and_leaves_the_form_untouched()
    {
        var probe = new RuleProviderProbe();
        await using var session = await AssistantTurnTestSession.CreateAsync("business", workerEnabled: false, configure: builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IAssistantChannelProvider>();
                services.AddSingleton(probe);
                services.AddScoped<IAssistantChannelProvider, RuleChannelProvider>();
            }));
        await FormsTestData.EnableAsync(session.Factory, session.TenantId!.Value);
        using var create = new HttpRequestMessage(HttpMethod.Post, "/api/organization/forms")
        {
            Content = JsonContent.Create(new
            {
                name = "Visita",
                audience = "Both",
                submitLabel = "Enviar",
                questions = new[] { new { type = "ShortText", label = "Motivo", required = false } },
            }),
        };
        create.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
        using var created = await session.Client.SendAsync(create, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var formId = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        var rulesUri = $"/api/organization/forms/{formId:D}/rules";
        var proposalUri = rulesUri + "/proposals";
        var request = new { text = "Pedí aprobación al recibir una respuesta." };

        using var unavailable = await session.Client.PostAsJsonAsync(proposalUri, request, Ct);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
        var problem = await unavailable.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(AssistantErrors.ChannelUnavailable.Code, problem.GetProperty("code").GetString());
        Assert.Equal(0, probe.Calls);

        var host = session.Host.Services;
        var model = await ScheduledModelAsync(host);
        host.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = model;
        using var scope = host.CreateScope();
        var services = scope.ServiceProvider;
        var daily = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var platform = await services.GetRequiredService<ApplicationDbContext>().Set<AssistantPlatformSettings>().SingleAsync(ct);
            platform.Update(platform.DefaultModelId, platform.AllowedModelIds, platform.Effort, 1,
                platform.MonthlyOrganizationBudget, platform.PersonalEnabled, platform.RetentionDays);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty,
                "Set the rule projection test limit", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(daily.IsSuccess, daily.Error.Code);

        using var proposed = await session.Client.PostAsJsonAsync(proposalUri, request, Ct);
        Assert.Equal(HttpStatusCode.OK, proposed.StatusCode);
        var response = await proposed.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var action = Assert.Single(response.GetProperty("rule").GetProperty("actions").EnumerateArray());
        Assert.Equal("RequestApproval", action.GetProperty("kind").GetString());
        Assert.False(action.TryGetProperty("roleId", out var role) && role.ValueKind != JsonValueKind.Null);

        using var reached = await session.Client.PostAsJsonAsync(proposalUri, request, Ct);
        Assert.Equal((HttpStatusCode)429, reached.StatusCode);
        var limit = await reached.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(AssistantErrors.LimitDailyReachedCode, limit.GetProperty("code").GetString());
        Assert.Equal(1, probe.Calls);
        using var existing = await session.Client.GetAsync(rulesUri, Ct);
        Assert.Equal(HttpStatusCode.OK, existing.StatusCode);
        var configuration = await existing.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(0, configuration.GetProperty("revision").GetInt32());
        Assert.Empty(configuration.GetProperty("rules").EnumerateArray());
        var quota = configuration.GetProperty("conversationQuota");
        Assert.Equal(1, quota.GetProperty("used").GetInt32());
        Assert.Equal(1, quota.GetProperty("limit").GetInt32());
        Assert.Equal(AssistantTurnTestSession.TestTimeZoneId, quota.GetProperty("timeZoneId").GetString());
        Assert.False(quota.GetProperty("monthlyExhausted").GetBoolean());
        Assert.Equal(1, probe.Calls);

        // La misma consulta, contada en la otra fecha de una zona anterior que todavía no terminó: sigue descontada.
        var moved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var counted = await db.Set<AssistantPlatformKeyDailyQuota>().SingleAsync(row => row.OrganizationId == session.TenantId, ct);
            db.Entry(counted).Property(row => row.DayUtc).CurrentValue = counted.DayUtc.AddDays(-1);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(moved.IsSuccess, moved.Error.Code);
        var kept = (await session.Client.GetFromJsonAsync<JsonElement>(rulesUri, Ct)).GetProperty("conversationQuota");
        Assert.Equal(1, kept.GetProperty("used").GetInt32());
        Assert.Equal(quota.GetProperty("resetsAtUtc").GetString(), kept.GetProperty("resetsAtUtc").GetString());
    }

    private static async Task ExpireBeforeProviderAsync(IServiceProvider provider, Guid tenantId, ConversationTurn turn)
    {
        using (var scope = provider.CreateScope())
        {
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            var configured = await services.GetRequiredService<AssistantChannelModelPolicy>().ResolveAsync(Ct);
            Assert.True(configured.IsSuccess, configured.Error.Code);
            var place = await services.GetRequiredService<AssistantChannelContextResolver>().ReadAsync(Ct);
            Assert.NotNull(place);
            var binding = new AssistantFinancialBinding(null, Access.Business, tenantId, turn.ChannelId, turn.ChannelConversationId);
            var admitted = await services.GetRequiredService<IAssistantChannelLedgerService>().AdmitAsync(turn, binding, configured.Value, place, Ct);
            Assert.True(admitted.IsSuccess, admitted.Error.Code);
            var forced = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                var row = await db.Set<AssistantTurnWork>().SingleAsync(item => item.Id == turn.TurnId, token);
                var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
                db.Entry(row).Property(item => item.CreatedAtUtc).CurrentValue = now.AddMinutes(-5);
                db.Entry(row).Property(item => item.DeadlineAtUtc).CurrentValue = now.AddMinutes(-2);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(forced.IsSuccess);
        }

        await provider.GetRequiredService<IAssistantTurnRunner>().RunAsync(turn.TurnId, Ct);
        using var check = provider.CreateScope();
        var database = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(AssistantFinancialState.Released, (await database.Set<AssistantFinancialOperation>()
            .SingleAsync(item => item.Id == turn.TurnId, Ct)).State);
        Assert.False(await database.Set<AssistantFinancialCall>().AnyAsync(item => item.OperationId == turn.TurnId, Ct));
    }

    internal static async Task<string> ScheduledModelAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IAssistantSettingsReader>();
        var platform = await reader.FindPlatformAsync(Ct);
        var models = await scope.ServiceProvider.GetRequiredService<IAssistantModelReader>().ListAllAsync(Ct);
        return models.Single(row => row.Id == platform.DefaultModelId).ProviderModelId;
    }

    internal static async Task ConfigureAgentAsync(IServiceProvider provider, Guid tenantId, ConversationAgentKnowledge? knowledge = null)
    {
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var settings = services.GetRequiredService<IConversationAgentSettings>();
        var config = AgentConfig(knowledge);
        var invalidOptions = await settings.ListOfferFormOptionsAsync(new ConversationAgentFormOptionsRequest { PageSize = 11 }, Ct);
        Assert.Equal("Validation.Failed", invalidOptions.Error.Code);
        var stored = await settings.SaveAsync(config, Ct);
        Assert.True(stored.IsSuccess, stored.Error.Code);
        Assert.Equal(RequestErrors.ConcurrencyConflict.Code, (await settings.SaveAsync(config, Ct)).Error.Code);
    }

    private static ConversationTurn CreateTurn(IServiceProvider services, Guid channelId, string text) =>
        new(Guid.CreateVersion7(), channelId, Guid.CreateVersion7(), new(StructuredRecipientKind.Contact, null, Guid.CreateVersion7()),
            StructuredConversationInbox.Customers,
            [new(Guid.CreateVersion7(), services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime, true, ConversationInputKind.Text, text)],
            [], [], [new(ConversationActionKind.AnswerFromKnowledge, "")]);

    private static async Task<Result> CheckChatAsync(IServiceProvider provider, Guid tenantId)
    {
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        return await services.GetRequiredService<IConversationAgentReader>().CheckCanTakeChatAsync(StructuredConversationInbox.Customers, Ct);
    }

    private static async Task<Result<ConversationProposal>> ProposeAsync(IServiceProvider provider, Guid tenantId, ConversationTurn turn)
    {
        using var scope = provider.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        Assert.Null(services.GetRequiredService<ITenantContext>().TenantKind);
        return await services.GetRequiredService<IConversationAgent>().ProposeAsync(turn, Ct);
    }

    internal sealed record RecordedContext(string[] Messages, string Time);

    internal sealed class ProviderProbe
    {
        internal ConcurrentQueue<RecordedContext> Contexts { get; } = new();
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource AllStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource FirstStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal string? Response { get; set; }
        internal string? FailureCode { get; set; }
        internal string? Instructions { get; set; }

        internal void Add(string text)
        {
            var timeStart = text.IndexOf('\n', StringComparison.Ordinal);
            using var document = JsonDocument.Parse(text.AsMemory(0, timeStart));
            var messages = document.RootElement.GetProperty("messages").EnumerateArray()
                .Select(message => message.GetProperty("text").GetString()!).ToArray();
            Contexts.Enqueue(new(messages, text[(timeStart + 1)..]));
            if (Contexts.Count >= 3) AllStarted.TrySetResult();
        }
    }

    internal sealed class FakeChannelProvider(ProviderProbe probe, ICurrentUser user, IExecutionActorContext actor, ApplicationDbContext db)
        : IAssistantChannelProvider
    {
        public bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages) => true;

        public Task<Result<IChatClient>> OpenAsync(AssistantChatBinding binding, CancellationToken ct) =>
            Task.FromResult(Result.Success<IChatClient>(new StubClient()));

        public async Task<AssistantChannelProviderResponse> InvokeAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
        {
            Assert.Null(user.UserId);
            Assert.Null(actor.Actor);
            Assert.Null(db.Database.CurrentTransaction);
            probe.Instructions = Assert.Single(messages, message => message.Role == ChatRole.System).Text;
            probe.Add(Assert.Single(messages, message => message.Role == ChatRole.User).Text);
            probe.FirstStarted.TrySetResult();
            await probe.Release.Task.WaitAsync(ct);
            if (probe.FailureCode is { } code) return new(null, null, code);
            return new(probe.Response ?? """
                {"actions":[{"kind":"AnswerFromKnowledge","reply":"Respuesta corta","used":[],"prefill":[]}]}
                """, new(10, 2, 0, 0, 0, 0, 0, true), null);
        }
    }

    private sealed class RuleProviderProbe
    {
        internal int Calls { get; set; }
    }

    private sealed class RuleChannelProvider(RuleProviderProbe probe, ApplicationDbContext db) : IAssistantChannelProvider
    {
        public bool Fits(AssistantChatBinding binding, IReadOnlyList<ChatMessage> messages) => true;

        public Task<Result<IChatClient>> OpenAsync(AssistantChatBinding binding, CancellationToken ct) =>
            Task.FromResult(Result.Success<IChatClient>(new StubClient()));

        public Task<AssistantChannelProviderResponse> InvokeAsync(IChatClient client, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
        {
            Assert.Null(db.Database.CurrentTransaction);
            Assert.Contains("propose_rule", Assert.Single(messages, message => message.Role == ChatRole.System).Text, StringComparison.Ordinal);
            Assert.Contains("Motivo", Assert.Single(messages, message => message.Role == ChatRole.User).Text, StringComparison.Ordinal);
            probe.Calls++;
            return Task.FromResult(new AssistantChannelProviderResponse("""
                {"rule":{"event":"Received","conditions":[],"actions":[{"kind":"RequestApproval","roleId":"10000000-0000-4000-8000-000000000002"}]}}
                """, new(10, 2, 0, 0, 0, 0, 0, true), null));
        }
    }

    private sealed class StubClient : IChatClient
    {
        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
