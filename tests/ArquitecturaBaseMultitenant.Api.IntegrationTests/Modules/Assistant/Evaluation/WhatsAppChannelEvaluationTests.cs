using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Configuration;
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

    private static ConversationProposal Answer(string text) =>
        new([new(null, ConversationActionKind.AnswerFromKnowledge, null, text, null, [], [])]);
}
