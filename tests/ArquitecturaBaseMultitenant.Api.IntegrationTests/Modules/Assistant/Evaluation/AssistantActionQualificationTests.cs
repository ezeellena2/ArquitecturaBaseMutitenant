using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantQualification;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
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
        // 1.000 tokens de entrada y 2.000 de salida: USD 0,022.
        var options = new ChatOptions { MaxOutputTokens = 2_000 };
        Assert.Equal(0.022m, budget.Reserve(messages, options));
        budget.Settle(0.022m, null);
        Assert.Equal(0.022m, budget.SpentUsd);
        budget.Reserve(messages, options);
        Assert.Throws<QualificationBudgetException>(() => budget.Reserve(messages, options));
        Assert.True(budget.Exhausted);
        Assert.Equal(2, budget.Calls);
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
