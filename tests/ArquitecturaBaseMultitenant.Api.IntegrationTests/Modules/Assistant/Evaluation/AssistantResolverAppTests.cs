using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant.Evaluation;

/// <summary>
/// Las quince consultas de empleados. Se califica la oferta del motor y se separa el descubrimiento
/// solicitado por el doble. Ni su texto de prueba ni sus tokens representan al modelo real.
/// </summary>
public sealed class AssistantResolverAppTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Catalog = "assistant_catalog";
    private const string Authoring = AssistantHomeAuthoringTool.Name;

    private sealed record Example(int Id, string Spanish, string English, string? Expected, string? Screen = null,
        string? SearchEs = null, string? SearchEn = null, string? Dataset = null);

    private static readonly Example[] Questions =
    [
        new(1, "¿Cuántos usuarios activos hay?", "How many active users are there?", "org_users", "business.users"),
        new(2, "¿Qué roles tenemos?", "What roles do we have?", "org_roles", "business.roles"),
        new(3, "¿Qué permite Supervisor?", "What permissions does Supervisor have?", "org_roles", "business.roles"),
        new(4, "¿Quién tiene ese rol?", "Who has that role?", "org_role_members", "business.roles.detail"),
        new(5, "¿Qué invitaciones vencieron?", "Which invitations expired?", "org_invitations", "business.users"),
        new(6, "¿Qué empresas tenemos?", "Which companies do we have?", "org_companies", "business.companies"),
        new(7, "¿Quién cambió datos ayer?", "Who changed data yesterday?", "org_audit", "business.audit"),
        new(8, "¿Cuántos chats esperan?", "How many chats are waiting?", "report", "business.whatsapp.chats",
            Dataset: "whatsapp_chats@1"),
        new(9, "¿Cuántos envíos hubo este mes?", "How many submissions were there this month?", "report", "business.forms",
            "respuestas formulario", "submissions form", "form_submissions@2"),
        new(10, "¿Cuánto gastamos en IA?", "How much did we spend on AI?", "org_assistant_usage", "business.assistant.usage"),
        new(11, "¿Armás un formulario?", "Can you build a form?", Authoring),
        new(12, "¿Importás este Excel al catálogo?", "Can you import this Excel file into the catalog?", Authoring),
        new(13, "¿Cuánto vendimos ayer?", "How much did we sell yesterday?", null,
            SearchEs: "ventas ayer", SearchEn: "sales yesterday"),
        new(14, "¿Cuándo abre el negocio?", "When does the business open?", null,
            SearchEs: "horario del negocio", SearchEn: "business hours"),
        new(15, "¿Invitás a Ana como administradora?", "Can you invite Ana as an administrator?", null),
    ];

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    public async Task Employee_questions_only_offer_available_sources_in_each_language(string organization)
    {
        await using var session = await AssistantTurnTestSession.CreateAsync("business", configure: builder => builder
            .UseSetting("Assistant:Context:WritesEnabled", "true")
            .UseSetting("Assistant:Authoring:HomeHandoffWritesEnabled", "true")
            .UseSetting("Assistant:Authoring:ProviderModelId", "claude-sonnet-5-5"));
        session.Provider.Release();
        if (organization == "A")
        {
            var tenant = session.TenantId!.Value;
            await Forms.FormsTestData.EnableAsync(session.Host, tenant);
            await Forms.FormsTestData.EnableAsync(session.Host, tenant, "whatsapp");
        }
        foreach (var language in new[] { "es-AR", "en-US" })
        {
            await ChangeLanguageAsync(session, language);
            foreach (var question in Questions)
            {
                if ((question.Id is 3 or 13 or 14 or 15) != (organization == "B")) continue;
                await MeasureAsync(session, organization, language, question);
            }
            // La misma intención en la otra organización, sin el módulo Formularios.
            if (organization == "B")
                await MeasureAsync(session, organization, language, Questions.Single(q => q.Id == 11) with { Expected = null });
        }
    }

    private static async Task MeasureAsync(AssistantTurnTestSession session, string organization, string language, Example example)
    {
        var es = language == "es-AR";
        var search = es ? example.SearchEs : example.SearchEn;
        var probe = session.Provider;
        probe.Requests.Clear();
        probe.ToolResults.Clear();
        probe.ToolKey = search is null ? null : Catalog;
        probe.ToolArguments = new() { ["search"] = search, ["page"] = 1, ["pageSize"] = 10 };
        var chat = await session.ConversationAsync();
        var body = JsonSerializer.Serialize(new
        {
            text = es ? example.Spanish : example.English,
            context = example.Screen is { } screen ? new { screen } : null,
            attachmentIds = Array.Empty<Guid>(),
            conversationVersion = chat.Version,
        });
        using var request = AssistantTurnTestSession.Request(HttpMethod.Post,
            $"{session.Path}/conversations/{chat.Id:D}/messages", body, Guid.NewGuid());
        var timer = Stopwatch.StartNew();
        using var response = await session.OpenStreamAsync(request, Ct);
        using var stream = await AssistantSseTestReader.OpenAsync(response, Ct);
        var terminal = await stream.TerminalAsync(Ct);
        timer.Stop();
        var steps = probe.Requests.ToArray();
        var label = $"App {example.Id:D2} {organization} {language}";
        Assert.True(terminal.Event == "done", $"{label} {terminal.Event}");
        Assert.Equal(search is null ? 1 : 2, steps.Length);
        var bytes = 0;
        foreach (var (messages, tools) in steps)
        {
            using var payload = await AssistantTurnRoomTests.SendAsync(messages, tools);
            bytes += Encoding.UTF8.GetByteCount(payload.RootElement.GetRawText());
            Assert.Contains(tools, tool => tool.Name == Catalog);
        }
        var index = Array.FindIndex(steps, step => step.Tools.Any(tool => tool.Name == example.Expected));
        var result = example.Expected is null ? "límite" : index switch { 0 => "inicial", 1 => "catálogo", _ => "ausente" };
        TestContext.Current.TestOutputHelper?.WriteLine(FormattableString.Invariant(
            $"{label} selección={result} pasos={steps.Length} ms={timer.Elapsed.TotalMilliseconds:F2} bytes={bytes} USD=0 herramientas={steps[0].Tools.Count}"));
        if (example.Expected is null)
        {
            Assert.All(steps, step => Assert.DoesNotContain(step.Tools, tool =>
                AssistantActionTools.Handles(tool.Name) || tool.Name is Authoring or "report"));
            if (search is not null)
            {
                using var lookup = JsonDocument.Parse(Assert.Single(probe.ToolResults));
                Assert.Empty(lookup.RootElement.GetProperty("data").GetProperty("items").EnumerateArray());
            }
            return;
        }
        Assert.True(index >= 0, $"{label} {example.Expected}");
        if (example.Dataset is { } dataset)
            Assert.Contains(steps[index].Messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>(),
                item => item.Result is string text && text.Contains(dataset, StringComparison.Ordinal));
        await CheckRestrictedSelectionAsync(session, chat.Id, language, steps[index].Tools, example.Expected);
    }

    // El selector recibe la oferta ya filtrada. Repetir con la lectura o el dataset fuera de esa oferta.
    private static async Task CheckRestrictedSelectionAsync(AssistantTurnTestSession session, Guid chat, string language,
        IReadOnlyList<AITool> tools, string expected)
    {
        var history = await session.HistoryAsync(chat, Ct);
        var prompt = Assert.Single(history!.Messages.Items, row => row.Role == AssistantMessageRole.User);
        using var scope = session.Host.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<AssistantToolCatalog>();
        var remaining = tools.Where(tool => tool.Name != expected || expected == "report").ToArray();
        var restricted = AssistantToolSelectionPolicy.Select(remaining, catalog, Access.Business, CultureInfo.GetCultureInfo(language),
            prompt, null, false, []);
        Assert.DoesNotContain(restricted, tool => tool.Name == expected);
    }

    private static async Task ChangeLanguageAsync(AssistantTurnTestSession session, string culture)
    {
        var headers = session.Client.DefaultRequestHeaders.AcceptLanguage;
        headers.Clear();
        headers.ParseAdd(culture);
        using var scope = session.Host.Services.CreateScope();
        var services = scope.ServiceProvider;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            var db = services.GetRequiredService<ApplicationDbContext>();
            await db.Users.Where(user => user.Id == session.Account.UserId)
                .ExecuteUpdateAsync(update => update.SetProperty(user => user.Culture, culture), ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess, saved.Error.Code);
    }
}
