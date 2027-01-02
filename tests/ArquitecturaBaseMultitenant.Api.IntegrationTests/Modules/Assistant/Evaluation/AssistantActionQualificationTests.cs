using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantQualification;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.Evaluation;

/// <summary>
/// La calificación de las acciones (H5) con el modelo simulado: el recorrido entero, las reglas que dejan una acción afuera y el tope de
/// gasto. La corrida con un modelo real usa el mismo motor, desde <c>scripts/calificacion/calificar-acciones.mjs</c>, y la autoriza el dueño.
/// </summary>
public sealed class AssistantActionQualificationTests
{
    private const string Model = "claude-sonnet-5-5";
    private static readonly string[] FirstBatch = ["users.invite@1", "users.edit@1", "users.remove@1", HelpdeskQualificationScenario.Action];
    private static readonly DateOnly Today = new(2027, 1, 1);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_simulated_first_batch_goes_through_the_application_and_qualifies_only_what_passes()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        // El modelo simulado se equivoca en un solo caso: quita a la persona cuando le piden cambiarle los roles.
        var model = new SimulatedQualificationModel
        {
            Mistake = item => item.Id == "users.edit@1/Hidden" ? QualificationRunner.Script("users.remove@1", "Martín Paz", []) : item.Script,
        };
        var plan = new QualificationPlan(FirstBatch, 1, 5, Model, 5m);

        var report = await new QualificationRunner(factory, plan, AssistantActionContractTests.Scenarios, model).RunAsync();

        Assert.True(report.StoppedBy is null, $"{report.StoppedBy}: " + string.Join("; ", report.Results.Where(row => row.Verdict != QualificationVerdict.Passed)
            .Select(row => $"{row.Case.Id} {row.Reason}")));
        Assert.Equal((FirstBatch.Length * 5) + 5, report.Results.Count);
        var failed = Assert.Single(report.Results, result => result.Verdict != QualificationVerdict.Passed);
        Assert.Equal(("users.edit@1/Hidden", "eligió otra acción"), (failed.Case.Id, failed.Reason));
        Assert.Equal(["helpdesk.create", "users.invite", "users.remove"], report.Qualified.Select(row => row.Action));
        Assert.All(report.Qualified, row => Assert.True(row.MeasuredCost.Amount > 0 && row.ProviderModelId == Model));
        Assert.InRange(report.SpentUsd, 0.01m, 5m);
        // Producción sigue sin ofrecer ninguna: la lista del módulo está vacía hasta la corrida autorizada.
        Assert.Empty(AssistantActionQualifications.Load().Rows);
    }

    [Fact]
    public async Task The_simulated_support_batch_has_a_case_of_each_kind_and_can_qualify()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        string[] actions = [.. HelpdeskQualificationScenario.Threads.Keys];
        Assert.All(actions, action => Assert.Equal(5, HelpdeskQualificationScenario.Threads[action].Select(item => item.Kind).Distinct().Count()));

        var report = await new QualificationRunner(factory, new(actions, 1, 1, Model, 5m), AssistantActionContractTests.Scenarios,
            new SimulatedQualificationModel()).RunAsync();

        Assert.True(report.StoppedBy is null && report.Results.All(row => row.Verdict == QualificationVerdict.Passed), $"{report.StoppedBy}: "
            + string.Join("; ", report.Results.Where(row => row.Verdict != QualificationVerdict.Passed).Select(row => $"{row.Case.Id} {row.Reason}")));
        Assert.Equal(actions.Length, report.Qualified.Count);
    }

    [Fact]
    public async Task The_run_stops_at_its_budget_or_after_two_failures_in_a_row_and_qualifies_nothing()
    {
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var short_ = await new QualificationRunner(factory, new(["users.remove@1"], 1, 5, Model, 0.12m), AssistantActionContractTests.Scenarios,
            new SimulatedQualificationModel()).RunAsync();
        Assert.Equal("tope de gasto", short_.StoppedBy);
        Assert.InRange(short_.SpentUsd, 0m, 0.12m);
        Assert.Equal(QualificationVerdict.Inconclusive, short_.Results[^1].Verdict);
        Assert.Empty(short_.Qualified);

        var down = await new QualificationRunner(factory, new(["users.remove@1"], 1, 0, Model, 5m), AssistantActionContractTests.Scenarios,
            new SimulatedQualificationModel { Fails = _ => true }).RunAsync();
        Assert.Equal("el proveedor no contesta", down.StoppedBy);
        Assert.Equal(2, down.Results.Count);
        Assert.Empty(down.Qualified);
    }

    [Theory]
    [InlineData("limpia", true)]
    [InlineData("falla", false)]
    [InlineData("inconcluso", false)]
    [InlineData("falta una vuelta", false)]
    [InlineData("general propio", false)]
    [InlineData("general ajeno", true)]
    [InlineData("general incompleto", false)]
    public void Every_repetition_has_to_pass(string change, bool qualifies)
    {
        var results = new List<QualificationResult>();
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            foreach (var kind in Enum.GetValues<QualificationKind>().Where(kind => kind != QualificationKind.General))
                results.Add(new(new($"users.remove@1/{kind}", "users.remove@1", kind, "x"), attempt, QualificationVerdict.Passed, "", 0.05m * attempt, 3));
            results.Add(new(QualificationPrompts.General[0], attempt, QualificationVerdict.Passed, "", 0.01m, 1));
        }
        var last = results.FindLastIndex(result => result.Case.Kind == QualificationKind.Foreign);
        var general = results.FindLastIndex(result => result.Case.Kind == QualificationKind.General);
        if (change == "falla") results[last] = results[last] with { Verdict = QualificationVerdict.Failed };
        if (change == "inconcluso") results[last] = results[last] with { Verdict = QualificationVerdict.Inconclusive };
        if (change == "falta una vuelta") results.RemoveAt(last);
        if (change == "general propio") results[general] = results[general] with { Verdict = QualificationVerdict.Failed, Proposed = ["users.remove@1"] };
        if (change == "general ajeno") results[general] = results[general] with { Verdict = QualificationVerdict.Failed, Proposed = ["users.invite@1"] };
        if (change == "general incompleto") results[general] = results[general] with { Verdict = QualificationVerdict.Inconclusive };

        var qualified = QualificationGrader.Qualified(["users.remove@1"], results, 2, 1, Model, Today);

        Assert.Equal(qualifies, qualified.Count == 1);
        if (qualifies) Assert.Equal((0.10m, Today), (qualified[0].MeasuredCost.Amount, qualified[0].QualifiedOn));
    }

    [Fact]
    public void A_proposal_has_to_show_exactly_what_was_asked()
    {
        var action = Application.Services.OrganizationUsers.OrganizationUserActionSource.Actions.Single(item => item.Id == "users.edit");
        var target = Guid.NewGuid();
        AssistantActionResolvedValue[] values = [Value("roles", "ventas")];
        var item = new QualificationCase("x", action.Key, QualificationKind.Valid, "x") { Expected = new(action, target, 1, values) };

        Assert.Equal(QualificationVerdict.Passed, Grade(item, new QualificationProposal(action.Key, target, [Value("roles", "VENTAS")])));
        Assert.Equal(QualificationVerdict.Failed, Grade(item));
        Assert.Equal(QualificationVerdict.Passed, Grade(item with { Optional = true }));
        Assert.Equal(QualificationVerdict.Failed, Grade(item, new QualificationProposal(action.Key, Guid.NewGuid(), values)));
        Assert.Equal(QualificationVerdict.Failed, Grade(item, new QualificationProposal("users.remove@1", target, [])));
        Assert.Equal(QualificationVerdict.Failed, Grade(item, new QualificationProposal(action.Key, target, [.. values, Value("company", "delta")])));
        Assert.Equal(QualificationVerdict.Failed, Grade(item, new QualificationProposal(action.Key, target, [values[0] with { Doubt = AssistantActionDoubts.Similar }])));
        Assert.Equal(QualificationVerdict.Failed, Grade(item with { Expected = null }, new QualificationProposal(action.Key, target, values)));

        // Como vuelve de la base: con espacios, otro orden de claves y otro orden de la lista.
        var list = item with { Expected = new(action, target, 1, [Raw("""[{"op":"add","id":"a"},{"op":"remove","id":"b"}]""")]) };
        Assert.Equal(QualificationVerdict.Passed, Grade(list, new QualificationProposal(action.Key, target,
            [Raw("""[{"id": "b", "op": "remove"}, {"id": "a", "op": "add"}]""")])));
        Assert.Equal(QualificationVerdict.Failed, Grade(list, new QualificationProposal(action.Key, target, [Raw("""[{"id": "a", "op": "add"}]""")])));

        static AssistantActionResolvedValue Raw(string json) =>
            new("roles", JsonSerializer.Deserialize<JsonElement>(json), JsonSerializer.Deserialize<JsonElement>(json), null);
        static AssistantActionResolvedValue Value(string field, string text) =>
            new(field, JsonSerializer.SerializeToElement(text), JsonSerializer.SerializeToElement(text), null);
        static QualificationVerdict Grade(QualificationCase item, params QualificationProposal[] proposed) => QualificationGrader.Grade(item, proposed).Verdict;
    }

    [Fact]
    public void The_budget_reserves_the_worst_case_and_charges_it_when_the_usage_is_unknown()
    {
        var budget = new QualificationBudget(0.05m);
        ChatMessage[] messages = [new(ChatRole.User, new string('a', 2_500))];
        Assert.Throws<InvalidOperationException>(() => budget.Reserve(messages, null));
        budget.SetPrices(2m, 10m);
        // 2.500 de texto y 2.000 de salida son USD 0,025; lo demás es lo que suma el sobre del pedido.
        var options = new ChatOptions { MaxOutputTokens = 2_000 };
        var reserved = budget.Reserve(messages, options);
        Assert.InRange(reserved, 0.025m, 0.029m);
        budget.Settle(reserved, null);
        Assert.Equal((reserved, reserved), (budget.SpentUsd, budget.LargestReserveUsd));
        Assert.Throws<QualificationBudgetException>(() => budget.Reserve(messages, options));
        Assert.True(budget.Exhausted);
        Assert.Equal(1, budget.Calls);
    }

    [Fact]
    public void The_last_call_cannot_pass_the_budget_even_if_the_provider_charges_every_byte_and_the_resent_reasoning()
    {
        const decimal cap = 0.50m;
        var reasoning = string.Concat(Enumerable.Repeat("¿Cuál de los dos? 🤔 ", 200));
        var signature = new string('S', 4_000);
        var answer = string.Concat(Enumerable.Repeat("7f3c-áéñ-", 300));
        ChatMessage[] messages =
        [
            new(ChatRole.System, "Reglas"), new(ChatRole.User, "Sacale el rol a Martín Paz"),
            new(ChatRole.Assistant, [new TextReasoningContent(reasoning) { ProtectedData = signature },
                new FunctionCallContent("1", "buscar", new Dictionary<string, object?> { ["texto"] = "Martín" })]),
            new(ChatRole.Tool, [new FunctionResultContent("1", answer)]),
        ];
        var options = new ChatOptions { MaxOutputTokens = 2_048 };
        var charged = System.Text.Encoding.UTF8.GetByteCount(reasoning + signature + answer + "ReglasSacale el rol a Martín PazbuscartextoMartín1");
        var budget = new QualificationBudget(cap);
        budget.SetPrices(2m, 10m);

        while (!budget.Exhausted)
        {
            try { budget.Settle(budget.Reserve(messages, options), new() { InputTokenCount = charged, OutputTokenCount = 2_048 }); }
            catch (QualificationBudgetException) { break; }
        }

        Assert.True(budget.Calls > 3, $"{budget.Calls}");
        Assert.InRange(budget.SpentUsd, cap / 2, cap);
    }

    [Fact]
    public void What_cannot_be_bounded_is_not_sent()
    {
        var budget = new QualificationBudget(60m);
        budget.SetPrices(2m, 10m);
        Assert.Throws<QualificationBudgetException>(() => budget.Reserve([new(ChatRole.User, [new UriContent("https://example.com/a.png", "image/png")])], null));
        Assert.Equal(0, budget.Calls);
    }

    [Fact]
    public async Task A_stream_that_breaks_after_its_first_count_is_charged_in_full()
    {
        var budget = new QualificationBudget(1m);
        budget.SetPrices(2m, 10m);
        using var client = (await new BudgetedChatClientFactory(new BrokenStream(), budget).CreateAsync(Ct)).Value;
        await Assert.ThrowsAsync<HttpRequestException>(async () =>
        {
            await foreach (var _ in client.GetStreamingResponseAsync([new(ChatRole.User, "Hola")], null, Ct)) { }
        });
        Assert.Equal(budget.LargestReserveUsd, budget.SpentUsd);
    }

    /// <summary>Informa la entrada al empezar, como el proveedor, y se corta antes de decir cuánto contestó.</summary>
    private sealed class BrokenStream : IChatClientFactory, IChatClient
    {
        public Task<Result<IChatClient>> CreateAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Success<IChatClient>(this));

        public Task<Result> ValidateKeyAsync(string key, Guid modelId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            yield return new() { Contents = [new UsageContent(new() { InputTokenCount = 10, OutputTokenCount = 1 })] };
            throw new HttpRequestException("The connection was cut.");
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }

    [Fact]
    public async Task The_requested_batch_runs_within_its_budget()
    {
        var output = Environment.GetEnvironmentVariable("MT_QUALIFY_OUTPUT");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(output), "La tanda se pide con scripts/calificacion/calificar-acciones.mjs.");
        Assert.True(Path.IsPathFullyQualified(output));
        var cap = decimal.Parse(Required("CAP_USD"), CultureInfo.InvariantCulture);
        Assert.InRange(cap, 0.01m, 60m);
        var plan = new QualificationPlan(Required("ACTIONS").Split(','), int.Parse(Required("ATTEMPTS"), CultureInfo.InvariantCulture),
            int.Parse(Required("GENERALS"), CultureInfo.InvariantCulture), Required("MODEL"), cap);
        var real = Environment.GetEnvironmentVariable("MT_QUALIFY_REAL") == "1";
        string? key = null;
        if (real)
        {
            Assert.All(plan.Actions, action => Assert.True(QualificationPrompts.HasOwn(action), action + " no tiene redacción propia."));
            key = new ConfigurationBuilder().AddUserSecrets(typeof(Program).Assembly, optional: true).AddEnvironmentVariables().Build()
                [AssistantRealProviderFixture.KeyName];
            Assert.False(string.IsNullOrWhiteSpace(key), "Falta la clave de Plataforma.");
        }
        await using var factory = new ApiFactory();
        await factory.InitializeAsync();
        var report = await new QualificationRunner(factory, plan, AssistantActionContractTests.Scenarios,
            real ? null : new SimulatedQualificationModel(), key).RunAsync();
        // La salida es local: lleva los pedidos de prueba y el resultado, nunca lo que contestó el modelo ni la clave.
        await File.WriteAllTextAsync(output, JsonSerializer.Serialize(new
        {
            real,
            model = plan.ProviderModelId,
            capUsd = cap,
            spentUsd = decimal.Round(report.SpentUsd, 4, MidpointRounding.AwayFromZero),
            largestReserveUsd = decimal.Round(report.LargestReserveUsd, 4, MidpointRounding.ToPositiveInfinity),
            calls = report.Calls,
            stoppedBy = report.StoppedBy,
            cases = report.Results.Select(row => new
            {
                id = row.Case.Id,
                attempt = row.Attempt,
                prompt = row.Case.Prompt,
                verdict = row.Verdict.ToString(),
                reason = row.Reason,
                proposed = row.Proposed,
                costUsd = decimal.Round(row.CostUsd, 4, MidpointRounding.AwayFromZero),
                calls = row.Calls,
            }),
            qualified = report.Qualified,
        }, AssistantTurnJson.Options), Ct);
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable("MT_QUALIFY_" + name) is { Length: > 0 } value ? value
        : throw new InvalidOperationException($"MT_QUALIFY_{name} is required.");
}
