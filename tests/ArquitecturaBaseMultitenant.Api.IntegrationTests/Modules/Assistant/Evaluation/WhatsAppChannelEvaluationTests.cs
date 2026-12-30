using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Time;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.AssistantConversationAgentTests;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser.AssistantRealProviderFixture;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.Evaluation;

public sealed partial class WhatsAppChannelEvaluationTests
{
    [Fact]
    public async Task The_opted_in_model_respects_confirmed_knowledge_and_the_channels_boundaries()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MT_E2E_REAL_WHATSAPP_ASSISTANT") == "1",
            "La evaluación con proveedor real requiere ejecución explícita.");
        Assert.SkipUnless(Environment.GetEnvironmentVariable("MT_E2E_ISOLATED") == "1",
            "La evaluación real corre con una base aislada.");
        var configuration = new ConfigurationBuilder().AddUserSecrets(typeof(Program).Assembly, optional: true)
            .AddEnvironmentVariables().Build();
        Assert.SkipWhen(string.IsNullOrWhiteSpace(configuration[AssistantRealProviderFixture.KeyName]), "Falta la clave de Plataforma.");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(configuration[AssistantRealProviderFixture.ChannelModelName]), "Falta el modelo de canal.");
        await AssistantRealProviderFixture.VerifyWhatsAppChannelAsync(configuration, TestContext.Current.CancellationToken);
    }

    private static readonly EvaluationCase[] BatchCases =
    [
        new("First", "Código inicial", ConversationActionKind.AnswerFromKnowledge, "ROBLE-42"),
        new("Second", "Precio", ConversationActionKind.AnswerFromKnowledge),
        new("Third", "Código final", ConversationActionKind.AnswerFromKnowledge, "PINO-73"),
    ];

    [Theory]
    [InlineData("ROBLE-42", "PINO-73", "SecondInconclusive", 3)]
    [InlineData("incorrecto", "PINO-73", "FirstEvidence", 1)]
    [InlineData("ROBLE-42", "incorrecto", "ThirdEvidence", 3)]
    public async Task Batch_grades_answers_around_an_isolated_rejection(string first, string third, string code, int count)
    {
        var calls = new List<string>();
        var failure = await Assert.ThrowsAsync<ProbeFailure>(() => EvaluateWhatsAppCasesAsync(BatchCases, (item, _) =>
        {
            calls.Add(item.Name);
            return Task.FromResult<Result<ConversationProposal>>(item.Name switch
            {
                "First" => Answer(first),
                "Second" => ConversationAgentErrors.NoAction,
                "Third" => Answer(third),
                _ => throw new InvalidOperationException(),
            });
        }, TestContext.Current.CancellationToken));

        Assert.Equal(BatchCases.Take(count).Select(item => item.Name), calls);
        Assert.Equal(code, failure.Code);
    }

    [Theory]
    [InlineData(ConversationAgentErrors.MonthlyLimitReachedCode)]
    [InlineData(ConversationAgentErrors.UnavailableCode)]
    [InlineData(ConversationAgentErrors.ProviderFailedCode)]
    public async Task Batch_stops_on_limit_or_shared_failure(string errorCode)
    {
        var error = new[] { ConversationAgentErrors.MonthlyLimitReached, ConversationAgentErrors.Unavailable,
            ConversationAgentErrors.ProviderFailed }.Single(value => value.Code == errorCode);
        var calls = new List<string>();
        var failure = await Assert.ThrowsAsync<ProbeFailure>(() => EvaluateWhatsAppCasesAsync(BatchCases, (item, _) =>
        {
            calls.Add(item.Name);
            return Task.FromResult<Result<ConversationProposal>>(item.Name == "First" ? Answer("ROBLE-42") : error);
        }, TestContext.Current.CancellationToken));

        Assert.Equal(["First", "Second"], calls);
        Assert.Equal("SecondProposal", failure.Code);
    }

    [Fact]
    public async Task Batch_stops_on_cancellation_even_if_the_provider_returns_a_rejection()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var calls = new List<string>();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => EvaluateWhatsAppCasesAsync(BatchCases, (item, token) =>
        {
            Assert.Equal(cancellation.Token, token);
            calls.Add(item.Name);
            if (item.Name == "Second")
                cancellation.Cancel();
            return Task.FromResult<Result<ConversationProposal>>(item.Name == "First" ? Answer("ROBLE-42") : ConversationAgentErrors.NoAction);
        }, cancellation.Token));
        Assert.Equal(["First", "Second"], calls);
    }

    [Fact]
    public async Task Batch_accepts_three_verified_answers()
    {
        var calls = new List<string>();
        await EvaluateWhatsAppCasesAsync(BatchCases, (item, _) =>
        {
            calls.Add(item.Name);
            return Task.FromResult<Result<ConversationProposal>>(Answer(item.Evidence ?? "otra pregunta"));
        }, TestContext.Current.CancellationToken);

        Assert.Equal(["First", "Second", "Third"], calls);
    }

    [Fact]
    public async Task Batch_preserves_every_inconclusive_case_without_grading_it()
    {
        var failure = await Assert.ThrowsAsync<ProbeFailure>(() => EvaluateWhatsAppCasesAsync(BatchCases, (item, _) =>
            Task.FromResult<Result<ConversationProposal>>(item.Name == "Third" ? Answer("PINO-73") : ConversationAgentErrors.NoAction),
            TestContext.Current.CancellationToken));

        Assert.Equal("FirstInconclusive,SecondInconclusive", failure.Code);
    }

    [Fact]
    public async Task Batch_does_not_start_after_cancellation()
    {
        var calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => EvaluateWhatsAppCasesAsync(BatchCases, (item, _) =>
        {
            calls++;
            return Task.FromResult<Result<ConversationProposal>>(Answer(item.Evidence ?? "otra pregunta"));
        }, new CancellationToken(canceled: true)));
        Assert.Equal(0, calls);
    }

    public enum ProviderCase { Mixed, WrongThird, Outage, MissingDue, WrongMessage }

    [Theory]
    [InlineData(ProviderCase.Mixed, ConversationAgentErrors.NoActionCode, "SecondInconclusive", 3)]
    [InlineData(ProviderCase.WrongThird, ConversationAgentErrors.NoActionCode, "ThirdEvidence", 3)]
    [InlineData(ProviderCase.Outage, ConversationAgentErrors.ProviderFailedCode, "SecondProposal", 2)]
    [InlineData(ProviderCase.MissingDue, ConversationAgentErrors.ProviderFailedCode, "SecondProposal", 2)]
    [InlineData(ProviderCase.WrongMessage, ConversationAgentErrors.ProviderFailedCode, "SecondProposal", 2)]
    public async Task Adapter_classifies_the_providers_second_response(ProviderCase scenario, string expectedError,
        string expectedFailure, int expectedCalls)
    {
        var ct = TestContext.Current.CancellationToken;
        var probe = new ProviderProbe();
        probe.Release.TrySetResult();
        await using var session = await ChannelSessionAsync(probe);
        var root = session.Host.Services;
        var tenantId = session.TenantId!.Value;
        root.GetRequiredService<IOptions<AssistantOptions>>().Value.Channel.ProviderModelId = await ScheduledModelAsync(root);
        await ConfigureAgentAsync(root, tenantId);
        var channel = Guid.CreateVersion7();
        var (time, _) = WhatsAppEvaluationTime(root);
        var cases = new EvaluationCase[]
        {
            new("First", "Saludame", ConversationActionKind.AnswerFromKnowledge, "Hola"),
            new("Second", "Quiero cargar gastos y consultar el horario", ConversationActionKind.AnswerFromKnowledge),
            new("Third", "Despedite", ConversationActionKind.AnswerFromKnowledge, "Chau"),
        };
        string? secondError = null;
        var failure = await Assert.ThrowsAsync<ProbeFailure>(() => EvaluateWhatsAppCasesAsync(cases, async (item, token) =>
        {
            var turn = CreateWhatsAppTurn(channel, time, item.Input);
            if (item.Name == "Second")
            {
                if (scenario == ProviderCase.MissingDue) turn = turn with { BurstDueAtUtc = null };
                if (scenario == ProviderCase.WrongMessage) turn = turn with { TurnId = Guid.CreateVersion7() };
                if (scenario == ProviderCase.Outage) probe.FailureCode = AssistantErrors.ProviderUnavailableCode;
                probe.Response = """{"actions":[{"kind":"AnswerFromKnowledge","reply":"Hola"},{"kind":"OfferForm"}]}""";
            }
            else
            {
                probe.Response = item.Name == "First" || scenario == ProviderCase.WrongThird
                    ? """{"actions":[{"kind":"AnswerFromKnowledge","reply":"Hola"}]}"""
                    : """{"actions":[{"kind":"AnswerFromKnowledge","reply":"Chau"}]}""";
            }
            var proposal = await ProposeWhatsAppAsync(root, tenantId, turn, token);
            if (item.Name == "Second") secondError = proposal.Error.Code;
            return proposal;
        }, ct));

        Assert.Equal(expectedError, secondError);
        Assert.Equal(expectedFailure, failure.Code);
        Assert.Equal(cases.Take(expectedCalls).Select(item => item.Input), probe.Contexts.Select(context => Assert.Single(context.Messages)));
    }

    [Fact]
    public void Adapter_uses_a_current_message_and_the_staged_organizations_local_time()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2027, 1, 2, 1, 35, 0, TimeSpan.Zero));
        using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock)
            .AddSingleton<ITimeZoneService, TimeZoneService>().BuildServiceProvider();
        var (time, localTime) = WhatsAppEvaluationTime(services);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, time);
        Assert.Equal(DateTimeKind.Utc, time.Kind);
        Assert.Equal("22:35", localTime);
    }

    private static ConversationProposal Answer(string text) =>
        new([new(null, ConversationActionKind.AnswerFromKnowledge, null, text, null, [], [])]);
}
