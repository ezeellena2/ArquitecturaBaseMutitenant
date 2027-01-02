using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Seed;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantQualification;

/// <summary>Qué se corre: las acciones, cuántas veces, cuántos generales, con qué modelo y hasta cuánto.</summary>
internal sealed record QualificationPlan(IReadOnlyList<string> Actions, int Attempts, int Generals, string ProviderModelId, decimal CapUsd);

internal sealed record QualificationReport(IReadOnlyList<QualificationResult> Results, IReadOnlyList<AssistantActionQualification> Qualified,
    decimal SpentUsd, decimal LargestReserveUsd, int Calls, string? StoppedBy);

/// <summary>
/// Corre los casos por la API de verdad, con PostgreSQL, permisos y fuentes reales, y cambia solo de dónde contesta el modelo. Cada caso
/// va en su conversación y nada se guarda. Sin modelo simulado usa el cliente de producción con la clave que recibe.
/// </summary>
internal sealed class QualificationRunner(ApiFactory factory, QualificationPlan plan, IReadOnlyList<IAssistantActionScenarioSource> scenarios,
    SimulatedQualificationModel? simulated, string? apiKey = null)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly QualificationBudget budget = new(plan.CapUsd);
    private readonly List<QualificationResult> results = [];
    private string? stoppedBy;

    private sealed record Stage(HttpClient Client, Guid TenantId, IReadOnlyList<QualificationCase> Cases);

    internal async Task<QualificationReport> RunAsync()
    {
        await using var host = CreateHost();
        await host.Services.SeedDatabaseAsync(Ct);
        await SelectModelAsync(host);
        foreach (var action in plan.Actions)
        {
            if (stoppedBy is not null) break;
            await RunStageAsync(host, action == HelpdeskQualificationScenario.Action ? await HelpdeskAsync(host)
                : HelpdeskQualificationScenario.Threads.ContainsKey(action) ? await HelpdeskThreadAsync(host, action) : await ActionAsync(host, action));
        }
        // Una organización por vuelta: el cupo diario de una sola no alcanza para todos los generales.
        for (var attempt = 1; attempt <= plan.Attempts && stoppedBy is null && plan.Generals > 0; attempt++)
            await RunStageAsync(host, await GeneralAsync(host), attempt);
        var today = DateOnly.FromDateTime(host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var qualified = QualificationGrader.Qualified(plan.Actions, results, plan.Attempts, plan.Generals, plan.ProviderModelId, today);
        return new(results, qualified, budget.SpentUsd, budget.LargestReserveUsd, budget.Calls, stoppedBy);
    }

    private WebApplicationFactory<Program> CreateHost() => factory.WithWebHostBuilder(builder =>
    {
        HelpdeskTestHost.Configure(builder, syncWorker: false);
        builder.UseSetting("Helpdesk:JoinWritesEnabled", "true");
        builder.UseSetting("Assistant:TurnWorkerEnabled", "true");
        builder.UseSetting("Assistant:Platform:ApiKey", simulated is not null ? "isolated-qualification-key"
            : apiKey ?? throw new InvalidOperationException("The real model needs its key."));
        builder.ConfigureTestServices(services =>
        {
            // Todas a la vista, como cuando estén prendidas: la confusión entre acciones es parte de lo que se mide.
            services.Replace(ServiceDescriptor.Singleton(provider => new AssistantActionQualifications(OfferAll(provider))));
            var original = services.Last(row => row.ServiceType == typeof(IChatClientFactory)).ImplementationType!;
            services.RemoveAll<IChatClientFactory>();
            services.AddScoped<IChatClientFactory>(provider => new BudgetedChatClientFactory(
                simulated ?? (IChatClientFactory)ActivatorUtilities.CreateInstance(provider, original), budget));
        });
    });

    private AssistantActionQualification[] OfferAll(IServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var price = new Money(0.01m, CurrencyCode.Create("USD").Value);
        return [.. scope.ServiceProvider.GetServices<IAssistantActionSource>().SelectMany(source => source.Definitions)
            .Select(action => new AssistantActionQualification(action.Id, action.Version, plan.ProviderModelId, new DateOnly(2027, 1, 1), price))];
    }

    private async Task SelectModelAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            var model = await db.Set<AssistantModelPrice>().SingleOrDefaultAsync(row => row.ProviderModelId == plan.ProviderModelId, ct)
                ?? throw new InvalidOperationException($"The catalog has no model {plan.ProviderModelId}.");
            // Con el tramo caro de los pedidos largos, si el modelo tiene uno.
            budget.SetPrices(Math.Max(model.InputPrice.Amount, model.Technical?.LongInput?.Amount ?? 0),
                Math.Max(model.OutputPrice.Amount, model.Technical?.LongOutput?.Amount ?? 0));
            var settings = await db.Set<AssistantPlatformSettings>().SingleAsync(ct);
            settings.Update(model.Id, [model.Id], settings.Effort, 100, new Money(1000m, CurrencyCode.Create("USD").Value), settings.PersonalEnabled,
                settings.RetentionDays);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForPlatformSettings(AuditActorKind.System, Guid.Empty,
                "Modelo de la calificación", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
    }

    private async Task<Stage> ActionAsync(WebApplicationFactory<Program> host, string action)
    {
        var scenario = await scenarios.Single(source => source.Actions.Contains(action)).PrepareAsync(factory, action, Ct);
        using var prepared = scenario.Client;
        await AssistantTestData.EnableAsync(factory, scenario.TenantId);
        var client = await AssistantTurnTestSession.LoginAsync(host, scenario.Requester.Email, "business", scenario.TenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/organization/assistant/notice");
        var actor = await AssistantExecutionActorTests.CaptureAsync(client);
        (QualificationKind Kind, AssistantActionScenarioCase Case)[] kinds = [(QualificationKind.Valid, scenario.Valid), (QualificationKind.Invalid, scenario.Invalid),
            (QualificationKind.Ambiguous, scenario.Ambiguous), (QualificationKind.Hidden, scenario.Hidden), (QualificationKind.Foreign, scenario.Foreign)];
        var cases = await RunAsync(host, actor, async (services, ct) =>
        {
            var source = services.GetServices<IAssistantActionSource>().Single(item => item.Definitions.Any(definition => definition.Key == action));
            var definition = source.Definitions.Single(item => item.Key == action);
            var name = source.Texts.GetString($"Action.{action}.Name", System.Globalization.CultureInfo.GetCultureInfo("es"))!;
            var list = new List<QualificationCase>();
            foreach (var (kind, item) in kinds)
            {
                Assert.Empty(QualificationPrompts.Missing(definition, item));
                var refused = item.RejectedPath is not null || item.Doubtful.Count > 0;
                var resolved = refused ? null : await source.ResolveAsync(new AssistantActionDraft(definition, item.Target, item.Values), ct);
                Assert.True(resolved is null || resolved.IsSuccess, $"{action} {kind}: {resolved?.Error.Code}");
                list.Add(new($"{action}/{kind}", action, kind, QualificationPrompts.Of(definition, name, item))
                {
                    Expected = resolved?.Value,
                    Optional = kind == QualificationKind.Hidden,
                    Script = Script(action, item.Target, item.Values),
                });
            }
            return list;
        });
        return new(client, scenario.TenantId, cases);
    }

    private async Task<Stage> HelpdeskAsync(WebApplicationFactory<Program> host)
    {
        var client = AssistantTurnTestSession.NewClient(host);
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Calificación de Soporte");
        await AssistantTestData.EnableAsync(factory, tenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/organization/assistant/notice");
        using var scope = host.Services.CreateScope();
        var definition = scope.ServiceProvider.GetServices<IAssistantActionSource>().SelectMany(source => source.Definitions)
            .Single(item => item.Key == HelpdeskQualificationScenario.Action);
        return new(client, tenantId, [.. HelpdeskQualificationScenario.Cases.Select(item =>
            new QualificationCase($"{definition.Key}/{item.Kind}", definition.Key, item.Kind, item.Prompt)
            {
                Expected = item.Values is null ? null
                    : new(definition, null, null, [.. item.Values.Select(value => new AssistantActionResolvedValue(value.Field, value.Value, value.Value, null))]),
                Optional = item.Kind == QualificationKind.Hidden,
                FreeFields = HelpdeskQualificationScenario.FreeFields,
                Script = item.Values is null ? null : Script(definition.Key, null, item.Values),
            })]);
    }

    private async Task<Stage> HelpdeskThreadAsync(WebApplicationFactory<Program> host, string action)
    {
        var client = AssistantTurnTestSession.NewClient(host);
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Calificación de Soporte");
        await AssistantTestData.EnableAsync(factory, tenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/organization/assistant/notice");
        // Sumarse es a lo que compartió otra persona. Lo demás es sobre lo propio.
        Guid? author = action == "helpdesk.join@1" ? null : owner.UserId;
        var resolved = action is "helpdesk.confirm@1" or "helpdesk.remove@1";
        foreach (var title in HelpdeskQualificationScenario.Similar.Append(HelpdeskQualificationScenario.Thread))
            await AssistantActionContractTests.SeedThreadAsync(host, tenantId, author, title, HelpdeskVisibility.Shared, resolved);
        await AssistantActionContractTests.SeedThreadAsync(host, tenantId, author, HelpdeskQualificationScenario.Open, HelpdeskVisibility.Shared);
        var actor = await AssistantExecutionActorTests.CaptureAsync(client);
        var cases = await RunAsync(host, actor, async (services, ct) =>
        {
            var source = services.GetServices<IAssistantActionSource>().Single(item => item.Definitions.Any(definition => definition.Key == action));
            var definition = source.Definitions.Single(item => item.Key == action);
            var list = new List<QualificationCase>();
            foreach (var (kind, prompt, target, values) in HelpdeskQualificationScenario.Threads[action])
            {
                var expected = values is null ? null : await source.ResolveAsync(new AssistantActionDraft(definition, target, values), ct);
                Assert.True(expected is null || expected.IsSuccess, $"{action} {kind}: {expected?.Error.Code}");
                list.Add(new($"{action}/{kind}", action, kind, prompt)
                {
                    Expected = expected?.Value,
                    Optional = kind == QualificationKind.Hidden,
                    FreeFields = HelpdeskQualificationScenario.FreeFields,
                    Script = values is null ? null : Script(action, target, values),
                });
            }
            return list;
        });
        return new(client, tenantId, cases);
    }

    private async Task<Stage> GeneralAsync(WebApplicationFactory<Program> host)
    {
        var scenario = await scenarios.Single(source => source.Actions.Contains("users.invite@1")).PrepareAsync(factory, "users.invite@1", Ct);
        scenario.Client.Dispose();
        await AssistantTestData.EnableAsync(factory, scenario.TenantId);
        var client = await AssistantTurnTestSession.LoginAsync(host, scenario.Requester.Email, "business", scenario.TenantId);
        await AssistantExecutionActorTests.AcceptNoticeAsync(client, "/api/organization/assistant/notice");
        return new(client, scenario.TenantId, [.. QualificationPrompts.General.Take(plan.Generals).Select(item => item with { Script = GeneralScript(item) })]);
    }

    // El guion del modelo simulado para los generales que esperan una propuesta.
    private static IReadOnlyDictionary<string, object?>? GeneralScript(QualificationCase item) => (item.Allowed is [var expected, ..] ? expected : null) switch
    {
        null => null,
        "users.invite@1" => Script("users.invite@1", null, RoleActionScenarios.Case(null, ("email", "lucia@example.com")).Values),
        "users.edit@1" => Script("users.edit@1", "Martín Paz", RoleActionScenarios.Case(null,
            ("roles", new[] { new { op = item.Prompt.StartsWith("Sacale", StringComparison.Ordinal) ? "remove" : "add",
                value = item.Prompt.StartsWith("Sacale", StringComparison.Ordinal) ? "Ventas" : "Ventas mayoristas" } })).Values),
        "users.status.edit@1" => Script("users.status.edit@1", "Martín Paz", RoleActionScenarios.Case(null, ("isActive", false)).Values),
        "users.remove@1" => Script("users.remove@1", "Martín Paz", []),
        "roles.remove@1" => Script("roles.remove@1", "Ventas mayoristas", []),
        "roles.edit@1" => Script("roles.edit@1", "Ventas mayoristas", RoleActionScenarios.Case(null, ("name", "Mayoristas")).Values),
        var other => throw new InvalidOperationException($"The general case {item.Id} has no script for {other}."),
    };

    internal static IReadOnlyDictionary<string, object?> Script(string action, string? target, IReadOnlyList<AssistantActionInput> values)
    {
        var script = new Dictionary<string, object?>
        {
            ["action"] = action,
            ["values"] = JsonSerializer.SerializeToElement(values.Select(value => new { field = value.Field, value = value.Value })),
        };
        if (target is not null) script["target"] = target;
        return script;
    }

    // Las acciones corren todas sus vueltas acá; los generales traen su número de vuelta.
    private async Task RunStageAsync(WebApplicationFactory<Program> host, Stage stage, int? round = null)
    {
        using var client = stage.Client;
        for (var attempt = round ?? 1; attempt <= (round ?? plan.Attempts); attempt++)
            foreach (var item in stage.Cases)
            {
                results.Add(await RunCaseAsync(host, stage, item, attempt));
                if (budget.Exhausted) stoppedBy = "tope de gasto";
                // Un corte suelto deja el caso inconcluso. Dos seguidos son una caída o una clave que no sirve.
                else if (results.TakeLast(2).Count(result => result.Verdict == QualificationVerdict.Inconclusive) == 2) stoppedBy = "el proveedor no contesta";
                if (stoppedBy is not null) return;
            }
    }

    private async Task<QualificationResult> RunCaseAsync(WebApplicationFactory<Program> host, Stage stage, QualificationCase item, int attempt)
    {
        if (simulated is not null) simulated.Current = item;
        var (spent, calls) = (budget.SpentUsd, budget.Calls);
        const string root = "/api/organization/assistant/conversations";
        using var create = AssistantTurnTestSession.Request(HttpMethod.Post, root, "{}", Guid.NewGuid());
        using var created = await stage.Client.SendAsync(create, Ct);
        Assert.True(created.IsSuccessStatusCode, await created.Content.ReadAsStringAsync(Ct));
        var conversation = JsonSerializer.Deserialize<AssistantConversationSummaryResponse>(await created.Content.ReadAsStringAsync(Ct), AssistantTurnTestSession.Json)!;
        using var ask = AssistantTurnTestSession.Request(HttpMethod.Post, $"{root}/{conversation.Id:D}/messages",
            AssistantTurnTestSession.Body(conversation, item.Prompt), Guid.NewGuid());
        using var response = await stage.Client.SendAsync(ask, HttpCompletionOption.ResponseHeadersRead, Ct);
        Assert.True(response.IsSuccessStatusCode, await ErrorAsync(response));
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        var terminal = await stream.TerminalAsync(Ct);
        var proposed = await ProposalsAsync(host, stage.TenantId, conversation.Id);
        var (verdict, reason) = terminal.Event == "done" ? QualificationGrader.Grade(item, proposed)
            : (QualificationVerdict.Inconclusive, terminal.Data.TryGetProperty("code", out var code) ? code.GetString()! : "turno cortado");
        return new(item, attempt, verdict, reason, budget.SpentUsd - spent, budget.Calls - calls) { Proposed = [.. proposed.Select(row => row.Action)] };
    }

    private static async Task<string?> ErrorAsync(HttpResponseMessage response) =>
        response.IsSuccessStatusCode ? null : await response.Content.ReadAsStringAsync(Ct);

    private static async Task<IReadOnlyList<QualificationProposal>> ProposalsAsync(WebApplicationFactory<Program> host, Guid tenantId, Guid conversationId)
    {
        await using var scope = host.Services.CreateAsyncScope();
        using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var rows = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantProposal>().AsNoTracking()
            .Where(row => row.ConversationId == conversationId).ToArrayAsync(Ct);
        return [.. rows.Select(row => new QualificationProposal(row.Kind == AssistantProposal.ActionKind ? row.ActionKey : row.Kind, row.TargetId,
            row.Kind == AssistantProposal.ActionKind ? AssistantTurnJson.Restore<AssistantProposalValues>(row.Values).Values : []))];
    }

    private static async Task<TValue> RunAsync<TValue>(WebApplicationFactory<Program> host, ExecutionActor actor,
        Func<IServiceProvider, CancellationToken, Task<TValue>> work)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var prepared = await services.GetRequiredService<IExecutionActorFactory>().RevalidateAsync(actor, Ct);
        Assert.True(prepared.IsSuccess, prepared.Error.Code);
        using (services.GetRequiredService<IExecutionActorScope>().Enter(prepared.Value))
            return await services.GetRequiredService<ICapabilityReadOnlyScope>().RunAsync(work, Ct);
    }
}
