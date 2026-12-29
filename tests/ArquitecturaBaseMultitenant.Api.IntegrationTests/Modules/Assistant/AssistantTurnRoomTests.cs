using System.Globalization;
using System.Net;
using System.Resources;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantTurns;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Actions;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// El lugar que hay en un pedido al modelo (<c>AssistantTechnicalLimits.MaxInputTokens</c>), con el catálogo real de Empresa, todos los módulos
/// prendidos y todas las acciones ofrecidas: lo que va siempre deja lugar para las lecturas de todos los días, y una que no entra no corta la
/// respuesta. Son turnos completos, con el motor, los permisos y la base reales.
/// </summary>
public sealed partial class AssistantTurnRoomTests(AssistantTurnRoomTests.Stage stage) : IClassFixture<AssistantTurnRoomTests.Stage>
{
    /// <summary>
    /// Lo que pueden pesar las instrucciones, las herramientas y las listas que van en cada pregunta. Lo que queda, 18.500, es lo que se guarda para
    /// que la respuesta siga (<see cref="AssistantTurnRunner.RoomToContinue"/>) y la lectura de todos los días que más ocupa: veinte filas de
    /// Auditoría, unos 10.300.
    /// </summary>
    private const int FixedCeiling = 32_700;

    /// <summary>Lo que la cota deja para lo que suma el proveedor por su cuenta: sus instrucciones para usar herramientas llegan a 675 tokens.</summary>
    private const int ProviderEnvelope = 1024;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private AssistantTurnTestSession Session => stage.Session;
    private AssistantTurnTestProvider Provider => stage.Session.Provider;

    [Fact]
    public void E1a_read_tools_state_each_page_size_and_identifier_constraint_once()
    {
        using var scope = Session.Host.Services.CreateScope();
        var tools = scope.ServiceProvider.GetRequiredService<AssistantToolCatalog>().All;
        var culture = CultureInfo.GetCultureInfo("es");
        var fields = tools.SelectMany(tool => tool.Schema(culture).GetProperty("properties").EnumerateObject()).ToArray();
        var sizes = fields.Where(field => field.NameEquals("pageSize")).Select(field => field.Value).ToArray();
        Assert.NotEmpty(sizes);
        Assert.All(sizes, size =>
        {
            Assert.Equal("integer", size.GetProperty("type").GetString());
            Assert.Equal([CapabilityLimits.SmallPageRows, CapabilityLimits.PageRows],
                size.GetProperty("enum").EnumerateArray().Select(item => item.GetInt32()).ToArray());
            Assert.False(size.TryGetProperty("minimum", out _));
            Assert.False(size.TryGetProperty("maximum", out _));
        });
        var ids = fields.Where(field => field.Value.TryGetProperty("format", out var format) && format.GetString() == "uuid").ToArray();
        Assert.NotEmpty(ids);
        Assert.All(ids, id => Assert.False(id.Value.TryGetProperty("maxLength", out _)));
    }

    /// <summary>Si falla al sumar una lectura, una acción o un reporte: acortá su descripción y su esquema antes de pensar en subir el tope.</summary>
    [Fact]
    public async Task What_goes_with_every_question_leaves_room_for_what_is_read()
    {
        await AnsweredAsync(await Session.ConversationAsync(), from: Screen("business.audit"));
        var (messages, tools) = Provider.Requests.Last();

        Assert.Contains(tools, tool => tool.Name == "org_audit");
        Assert.Contains(tools, tool => tool.Name == "assistant_catalog");
        Assert.DoesNotContain(tools, tool => tool.Name is "org_forms" or "org_invitations" or "org_brand" or "report");
        var weight = Weigh(messages, tools);
        TestContext.Current.TestOutputHelper?.WriteLine($"Peso fijo de la consulta: {weight}. Margen hasta {FixedCeiling}: {FixedCeiling - weight}.");
        var heaviest = tools.Select(tool => (tool.Name, Tokens: Weigh([], [tool]) - Weigh([], []))).OrderByDescending(tool => tool.Tokens);
        Assert.True(weight <= FixedCeiling, $"Lo que va en cada pregunta pesa {weight} y su tope es {FixedCeiling}. Las herramientas, de mayor a menor: "
            + string.Join(", ", heaviest.Select(tool => $"{tool.Name} {tool.Tokens}")));
    }

    [Theory]
    [InlineData("¿Cuántos usuarios activos hay?", "business.users", "org_users")]
    [InlineData("¿Qué permite Supervisor?", null, "org_roles")]
    [InlineData("¿Quién cambió datos ayer?", "business.audit", "org_audit")]
    [InlineData("¿Cuánto vendimos ayer?", null, "assistant_catalog")]
    [InlineData("Which invitations expired?", "business.audit", "org_invitations")]
    public async Task Only_relevant_reads_reach_the_provider(string question, string? screen, string expected)
    {
        var answer = await stage.AskAsync(await Session.ConversationAsync(), null, null, screen is null ? null : Screen(screen), question);
        Assert.Equal("done", answer.Event);
        var names = Provider.Requests.First().Tools.Select(tool => tool.Name).ToArray();
        Assert.Contains(expected, names);
        Assert.Contains("assistant_catalog", names);
        Assert.DoesNotContain("org_form_record_columns", names);
        Assert.DoesNotContain("report", names);
    }

    [Fact]
    public async Task Catalog_search_offers_the_discovered_read_only_on_the_next_step()
    {
        var answer = await stage.AskAsync(await Session.ConversationAsync(), "assistant_catalog",
            new() { ["search"] = "invitaciones", ["page"] = 1, ["pageSize"] = 10 },
            Screen("business.audit"));
        Assert.Equal("done", answer.Event);
        Assert.Contains("org_invitations", Session.LastToolResult(), StringComparison.Ordinal);
        Assert.DoesNotContain(Provider.Requests.First().Tools, item => item.Name == "org_invitations");
        Assert.Contains(Provider.Requests.Last().Tools, item => item.Name == "org_invitations");
        Assert.DoesNotContain(Provider.Requests.Last().Tools, item => item.Name == "org_form_record_columns");
    }

    [Theory]
    [InlineData("¿Cuántos chats hay esperando respuesta?")]
    [InlineData("How many chats are waiting for a reply?")]
    public async Task Counts_without_a_direct_read_offer_the_authorized_dataset_for_this_screen(string question)
    {
        var chat = await Session.ConversationAsync();
        await AnsweredAsync(chat, from: Screen("business.whatsapp.chats"), question: question);
        var (messages, tools) = Provider.Requests.First();
        Assert.Contains(tools, item => item.Name == "report");
        Assert.Contains(messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>(),
            result => result.Result is string text && text.Contains("whatsapp_chats@1", StringComparison.Ordinal));

        // El modelo puede tener report para otras áreas sin poder consultar los chats.
        var current = (await Session.HistoryAsync(chat.Id, Ct))!;
        var prompt = Assert.Single(current.Messages.Items, message => message.Role == AssistantMessageRole.User);
        using var scope = Session.Host.Services.CreateScope();
        var catalog = scope.ServiceProvider.GetRequiredService<AssistantToolCatalog>();
        var restricted = AssistantToolSelectionPolicy.Select(tools, catalog, Access.Business, CultureInfo.GetCultureInfo("es"),
            prompt, null, false, []);
        Assert.DoesNotContain(restricted, tool => tool.Name == "report");
    }

    [Theory]
    [InlineData("org_audit")]
    [InlineData("org_users")]
    [InlineData("org_invitations")]
    [InlineData("org_company_members")]
    public async Task Twenty_usual_rows_fit_at_the_first_try_in_a_new_chat(string tool)
    {
        await AnsweredAsync(await Session.ConversationAsync(), tool, stage.TwentyRowsOf(tool), Screen("business.audit"));

        using var read = JsonDocument.Parse(Assert.Single(Provider.ToolResults));
        var rows = read.RootElement.GetProperty("data").GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(20, rows.Length);
        Assert.InRange(RoomLeft(), 0, AssistantTechnicalLimits.MaxInputTokens);
        if (tool == "org_audit") Assert.All(rows, row => Assert.Equal(4, row.GetProperty("changes").GetArrayLength()));
    }

    [Fact]
    public async Task Standing_on_a_form_of_forty_questions_ten_users_fit_too()
    {
        await AnsweredAsync(await Session.ConversationAsync(), "org_users", new() { ["page"] = 1, ["pageSize"] = 10 },
            Screen("business.forms.detail", "form", stage.FormId));

        Assert.Contains(Provider.Requests.First().Tools, item => item.Name == "org_users");
        using var screen = JsonDocument.Parse(Provider.PreloadedScreenContexts.Last());
        Assert.Equal(40, screen.RootElement.GetProperty("record").GetProperty("data").GetProperty("data").GetProperty("questions").GetArrayLength());
        using var read = JsonDocument.Parse(Assert.Single(Provider.ToolResults));
        Assert.Equal(10, read.RootElement.GetProperty("data").GetProperty("items").GetArrayLength());
        Assert.InRange(RoomLeft(), 0, AssistantTechnicalLimits.MaxInputTokens);
    }

    /// <summary>
    /// La cota es segura porque ningún token ocupa menos de un byte: tiene que contar, como poco, cada byte que manda el adaptador de verdad.
    /// </summary>
    [Fact]
    public async Task The_bound_never_counts_less_than_what_travels_to_the_provider()
    {
        await AnsweredAsync(await Session.ConversationAsync(), "org_audit", [], Screen("business.audit"));
        var (messages, tools) = Provider.Requests.Last();

        using var sent = await SendAsync(messages, tools);

        Assert.Equal(tools.Count, sent.RootElement.GetProperty("tools").GetArrayLength());
        Assert.InRange(Travels(sent.RootElement), 1, Weigh(messages, tools) - ProviderEnvelope);
    }

    /// <summary>
    /// Lo mismo con cada herramienta por separado, de todos los accesos: a quien tiene pocos permisos le van pocas, y lo que se cuente de menos
    /// en una no lo compensan las demás.
    /// </summary>
    [Fact]
    public async Task The_bound_covers_each_tool_by_itself()
    {
        var culture = CultureInfo.GetCultureInfo("es");
        using var scope = Session.Host.Services.CreateScope();
        AITool[] tools =
        [
            .. scope.ServiceProvider.GetRequiredService<AssistantToolCatalog>().All.Select(tool => Declare(tool.Key, tool.Description(culture), tool.Schema(culture))),
            .. AssistantActionTools.Keys.Select(key => Declare(key, key, AssistantActionTools.Schema(key))),
            .. new[] { AssistantAuthoringTools.ReadForms, AssistantAuthoringTools.ReadCatalogs, AssistantAuthoringTools.ProposeForm,
                AssistantAuthoringTools.ProposeCatalog, AssistantAuthoringTools.Decline }.Select(key => Declare(key, key, AssistantAuthoringTools.Schema(key))),
            Declare(AssistantReportBuilder.ToolKey, AssistantReportBuilder.ToolKey, AssistantReportBuilder.Schema),
        ];

        using var sent = await SendAsync([new ChatMessage(ChatRole.User, "Hola")], tools);

        var uncovered = sent.RootElement.GetProperty("tools").EnumerateArray().Zip(tools)
            .Select(pair => (pair.Second.Name, Missing: Travels(pair.First) - (Weigh([], [pair.Second]) - Weigh([], []))))
            .Where(tool => tool.Missing > 0).Select(tool => $"{tool.Name} {tool.Missing}").ToArray();
        Assert.True(uncovered.Length == 0, "La cota cuenta de menos en: " + string.Join(", ", uncovered));

        static AITool Declare(string key, string description, JsonElement schema) => AIFunctionFactory.CreateDeclaration(key, description, schema);
    }

    /// <summary>
    /// A la IA le llega el aviso en lugar de los datos, y nada de lo que no leyó queda anotado: ni el enlace «Ver…», ni la consulta, ni las
    /// personas. Con menos filas entra, y recién entonces queda.
    /// </summary>
    [Fact]
    public async Task A_read_that_does_not_fit_reaches_the_model_as_a_notice_and_is_noted_only_when_it_fits()
    {
        using var weight = stage.WeighRoles(arguments => arguments.PageSize * (AssistantTechnicalLimits.MaxInputTokens / 20));
        var chat = await Session.ConversationAsync();

        await AnsweredAsync(chat, "org_roles", new() { ["page"] = 1, ["pageSize"] = 20 });

        Assert.Contains("con menos filas, de a una página o con un filtro", NoticeOf(Assert.Single(Provider.ToolResults)), StringComparison.Ordinal);
        var unread = await stage.LastReplyAsync(chat.Id);
        Assert.Null(unread.ContextJson);
        Assert.DoesNotContain(stage.NamedPersonId, unread.SubjectUserIds);

        Provider.ToolCycles = 2;
        Provider.ToolArgumentsAt = call => new() { ["page"] = 1, ["pageSize"] = call == 1 ? 20 : 10 };
        await AnsweredAsync(chat, "org_roles");

        var results = Provider.ToolResults.ToArray();
        Assert.Contains("tooLarge", results[0], StringComparison.Ordinal);
        Assert.Contains("Rol pesado", results[1], StringComparison.Ordinal);
        var read = await stage.LastReplyAsync(chat.Id);
        Assert.Contains("business.roles", read.ContextJson, StringComparison.Ordinal);
        Assert.Contains("org_roles@1", read.ContextJson, StringComparison.Ordinal);
        Assert.Contains(stage.NamedPersonId, read.SubjectUserIds);
    }

    /// <summary>Tampoco entra con diez filas, y la IA insiste hasta su última llamada: ahí el aviso ya no la manda a pedir de nuevo.</summary>
    [Fact]
    public async Task Insisting_up_to_the_last_call_still_ends_with_an_answer()
    {
        using var weight = stage.WeighRoles(_ => 60_000);
        Provider.ToolCycles = AssistantTechnicalLimits.MaxCallsPerTurn - 1;
        var before = Provider.Calls;

        await AnsweredAsync(await Session.ConversationAsync(), "org_roles", new() { ["page"] = 1, ["pageSize"] = 10 });

        Assert.Equal(AssistantTechnicalLimits.MaxCallsPerTurn, Provider.Calls - before);
        var notices = Provider.ToolResults.Select(NoticeOf).ToArray();
        Assert.All(notices[..^1], notice => Assert.Contains("Pedilo otra vez", notice, StringComparison.Ordinal));
        Assert.Contains("ya no podés volver a pedirlo", notices[^1], StringComparison.Ordinal);
    }

    /// <summary>
    /// Varias en el mismo paso: la que no entra no deja sin respuesta a las demás. Tampoco una que entraría sola, pero sin lugar para contestar
    /// la que sigue.
    /// </summary>
    [Fact]
    public async Task Each_tool_of_a_step_gets_its_answer_even_when_one_does_not_fit()
    {
        const int small = 40;
        using (stage.WeighRoles(arguments => arguments.Page == 2 ? 60_000 : 3_000))
        {
            await AskInOneStepAsync(3);
            Assert.Equal([false, true, false], Provider.ToolResults.Select(IsNotice));
        }

        int left;
        using (stage.WeighRoles(_ => small))
        {
            await AskInOneStepAsync(2);
            left = RoomLeft();
        }
        using (stage.WeighRoles(arguments => arguments.Page == 1 ? small + left + 50 : small))
        {
            await AskInOneStepAsync(2);
            Assert.Equal([true, false], Provider.ToolResults.Select(IsNotice));
        }

        async Task AskInOneStepAsync(int calls)
        {
            Provider.ToolCallsPerRound = calls;
            Provider.ToolArgumentsAt = call => new() { ["page"] = call, ["pageSize"] = 10 };
            await AnsweredAsync(await Session.ConversationAsync(), "org_roles");
        }
    }

    /// <summary>
    /// El pedido crece solo por el final. El razonamiento de la IA vale únicamente con la conversación exacta que lo produjo: si cambia algo que ya
    /// se le mandó, el proveedor puede rechazar el pedido siguiente. Dos lecturas grandes seguidas: una primera que deja justo el lugar para seguir,
    /// y una que entraría, pero se lo comería.
    /// </summary>
    [Theory]
    [InlineData(-20)]
    [InlineData(AssistantTurnRunner.RoomToContinue - 200)]
    public async Task Each_request_of_a_turn_starts_exactly_as_the_one_before(int beyond)
    {
        const int small = 40;
        int left;
        using (stage.WeighRoles(_ => small))
        {
            await AnsweredAsync(await Session.ConversationAsync(), "org_roles", new() { ["page"] = 1, ["pageSize"] = 10 });
            left = RoomLeft();
        }
        using var weight = stage.WeighRoles(_ => small + left + beyond);
        Provider.ToolCycles = 2;
        Provider.ToolArgumentsAt = call => new() { ["page"] = call, ["pageSize"] = 10 };

        await AnsweredAsync(await Session.ConversationAsync(), "org_roles");

        var requests = Provider.Sent.ToArray();
        Assert.Equal(3, requests.Length);
        foreach (var (before, after) in requests.Zip(requests.Skip(1)))
            Assert.Equal(before, after.Take(before.Length));
        Assert.Equal([beyond > 0, true], Provider.ToolResults.Select(IsNotice));
    }

    /// <summary>Una lectura entra solo si deja lugar para seguir: la propuesta que la IA prepara después llega entera, con su tarjeta.</summary>
    [Fact]
    public async Task What_fits_leaves_room_to_go_on_and_an_accepted_proposal_arrives_whole()
    {
        const string request = "¿Qué roles hay? Creá un rol.";
        const int small = 40;
        int left;
        using (stage.WeighRoles(_ => small))
        {
            await AnsweredAsync(await Session.ConversationAsync(), "org_roles", new() { ["page"] = 1, ["pageSize"] = 10 }, question: request);
            left = RoomLeft();
        }
        using var weight = stage.WeighRoles(_ => small + left - 20);
        Provider.ToolCycles = 2;
        Provider.ToolKeyAt = call => call == 1 ? "org_roles" : AssistantActionTools.ProposeKey;
        Provider.ToolArgumentsAt = call => call == 1 ? new() { ["page"] = 1, ["pageSize"] = 10 } : new()
        {
            ["action"] = "roles.create@1",
            ["values"] = new object[]
            {
                new { field = RoleActionSource.NameField, value = "Cobranzas" },
                new { field = RoleActionSource.ScopeField, value = "Toda la organización" },
                new { field = RoleActionSource.PermissionsField, value = new[] { "Ver la auditoría" } },
            },
        };
        var chat = await Session.ConversationAsync();

        var terminal = await AnsweredAsync(chat, "org_roles", question: request);

        var results = Provider.ToolResults.ToArray();
        Assert.Contains("Rol pesado", results[0], StringComparison.Ordinal);
        Assert.Contains("\"outcome\":\"accepted\"", results[1], StringComparison.Ordinal);
        Assert.Equal("roles.create", terminal.Data.GetProperty("message").GetProperty("proposal").GetProperty("action").GetString());
    }

    /// <summary>
    /// Hay un reporte por respuesta: el que la IA no llegó a leer no se guarda, así que puede pedirlo de nuevo. En su última llamada entra, porque
    /// después ya no sigue nada y no hace falta guardar lugar.
    /// </summary>
    [Fact]
    public async Task A_report_that_did_not_fit_is_not_saved_and_fits_in_the_last_call()
    {
        const int small = 40;
        int spare;
        using (stage.WeighRoles(_ => small))
        {
            await AskForReportsAsync(1);
            spare = RoomLeft();
        }

        // Con esto en la primera lectura, al reporte le faltan cien bytes para entrar y al aviso no.
        using var weight = stage.WeighRoles(_ => small + spare + 100);
        var terminal = await AskForReportsAsync(AssistantTechnicalLimits.MaxCallsPerTurn - 2);

        var results = Provider.ToolResults.ToArray();
        Assert.Equal([false, true, true, false], results.Select(IsNotice));
        using var accepted = JsonDocument.Parse(results[^1]);
        Assert.Equal(accepted.RootElement.GetProperty("reportId").GetGuid(),
            terminal.Data.GetProperty("message").GetProperty("report").GetProperty("id").GetGuid());

        async Task<AssistantSseTestReader.Frame> AskForReportsAsync(int reports)
        {
            Provider.ToolCycles = 1 + reports;
            Provider.ToolKeyAt = call => call == 1 ? "org_roles" : "report";
            Provider.ToolArgumentsAt = call => call == 1 ? new() { ["page"] = 1, ["pageSize"] = 10 } : new()
            {
                ["dataset"] = "audit_entries@1",
                ["query"] = new
                {
                    groupBy = new[] { new { dimension = "entity_type" }, new { dimension = "action" } },
                    metrics = new[] { new { key = "count" }, new { key = "actors" } },
                },
            };
            return await AnsweredAsync(await Session.ConversationAsync(), "org_roles", question: "¿Qué roles hay? Hacé un reporte.");
        }
    }

    /// <summary>
    /// Un registro que no deja lugar para seguir va solo con su identificador, sin enlace. Con él, la IA pide la parte que le haga falta.
    /// </summary>
    [Fact]
    public async Task A_screen_record_that_leaves_no_room_goes_by_its_id_and_the_model_can_ask_for_a_part()
    {
        await AnsweredAsync(await Session.ConversationAsync(), from: Screen("business.roles.detail", "role", stage.SalesRoleId));
        var left = RoomLeft();
        using var weight = stage.WeighRoles(arguments => arguments.PageSize == 10 ? 1_000 : left + 4_000);
        var chat = await Session.ConversationAsync();

        await AnsweredAsync(chat, from: Screen("business.roles.detail", "role", stage.SalesRoleId));

        using var screen = JsonDocument.Parse(Provider.PreloadedScreenContexts.Last());
        Assert.Equal("business.roles.detail", screen.RootElement.GetProperty("screen").GetString());
        var record = screen.RootElement.GetProperty("record");
        Assert.Equal(("tooLarge", stage.SalesRoleId), (record.GetProperty("status").GetString(), record.GetProperty("id").GetGuid()));
        Assert.Contains("pedí con su identificador solo la parte que necesites", record.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.False(record.TryGetProperty("data", out _));
        Assert.Null((await stage.LastReplyAsync(chat.Id)).ContextJson);

        await AnsweredAsync(await Session.ConversationAsync(), "org_roles", new() { ["roleId"] = stage.SalesRoleId.ToString("D"), ["page"] = 1, ["pageSize"] = 10 },
            Screen("business.roles.detail", "role", stage.SalesRoleId));
        Assert.Contains("Rol pesado", Assert.Single(Provider.ToolResults), StringComparison.Ordinal);
    }

    /// <summary>Lo que no entra por sí solo no lo trajo ninguna herramienta: la persona lee lo de siempre y no se llama a la IA.</summary>
    [Fact]
    public async Task A_conversation_that_does_not_fit_by_itself_still_says_so()
    {
        var chat = await Session.ConversationAsync();
        await stage.WriteAsync(chat.Id, messages: 7, length: 8_000);
        var before = Provider.Calls;

        var terminal = await stage.AskAsync(chat, null, null, null);

        Assert.Equal(("error", AssistantErrors.ProviderContextTooLargeCode), (terminal.Event, terminal.Data.GetProperty("code").GetString()));
        Assert.Equal(before, Provider.Calls);
    }

    [Theory]
    [InlineData("es-AR", "¿Qué cambió esta semana?", false)]
    [InlineData("en-US", "What changed this week?", false)]
    [InlineData("es-AR", "¿Qué avisos tengo?", true)]
    [InlineData("en-US", "What notices do I have?", true)]
    public async Task Both_languages_keep_the_common_bounds_in_the_serialized_request(string language, string question, bool notices)
    {
        var headers = Session.Client.DefaultRequestHeaders.AcceptLanguage;
        headers.Clear();
        headers.ParseAdd(language);
        try
        {
            await stage.ChangeLanguageAsync(language);
            await AnsweredAsync(await Session.ConversationAsync(), from: Screen("business.audit"), question: question);
            var (messages, tools) = Provider.Requests.Last();
            var weight = Weigh(messages, tools);
            using var sent = await SendAsync(messages, tools);
            var actual = sent.RootElement;
            var sentTools = actual.GetProperty("tools");
            var bytes = Encoding.UTF8.GetByteCount(actual.GetRawText());
            Assert.Contains($"page 1..{CapabilityLimits.MaxInteger}", messages[0].Text, StringComparison.Ordinal);
            Assert.Contains($" {CapabilityLimits.MaxTextLength} ", messages[0].Text, StringComparison.Ordinal);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{language} herramientas={tools.Count} peso={weight} margen={FixedCeiling - weight} bytes={bytes} texto={Travels(actual)}");
            Assert.Distinct(tools.Select(tool => tool.Name));
            Assert.Equal(tools.Count, sentTools.GetArrayLength());
            Assert.InRange(Travels(actual), 1, weight - ProviderEnvelope);
            Assert.Equal(notices, tools.Any(tool => tool.Name == "my_notices"));
            var bell = language == "en-US" ? "Your bell" : "Tu campana";
            if (notices) Assert.Contains(bell, sentTools.GetRawText(), StringComparison.Ordinal);
            else Assert.DoesNotContain(bell, sentTools.GetRawText(), StringComparison.Ordinal);
            Assert.InRange(weight, 1, FixedCeiling);
        }
        finally
        {
            headers.Clear();
            await stage.ChangeLanguageAsync("es-AR");
        }
    }

    private static object Screen(string screen) => new { screen };
    private static object Screen(string screen, string type, Guid id) => new { screen, record = new { type, id = id.ToString("D") } };

    private async Task<AssistantSseTestReader.Frame> AnsweredAsync(AssistantConversationSummaryResponse chat, string? tool = null,
        Dictionary<string, object?>? arguments = null, object? from = null, string? question = null)
    {
        question ??= tool is null ? "¿Qué cambió esta semana?" : Session.QuestionFor(tool);
        var terminal = await stage.AskAsync(chat, tool, arguments, from, question);
        Assert.True(terminal.Event == "done", $"{tool}: {terminal.Data}");
        return terminal;
    }

    private static bool IsNotice(string result) => result.Contains("\"outcome\":\"tooLarge\"", StringComparison.Ordinal);

    private static string NoticeOf(string result)
    {
        using var notice = JsonDocument.Parse(result);
        Assert.Equal("tooLarge", notice.RootElement.GetProperty("outcome").GetString());
        return notice.RootElement.GetProperty("message").GetString()!;
    }

    private static long Weigh(IReadOnlyList<ChatMessage> messages, IReadOnlyList<AITool> tools) => AssistantTurnContextGuard.Tokens(messages, tools,
        new AssistantChatBinding(AssistantMode.PlatformKey, Guid.Empty, "claude-sonnet-5-5", AssistantEffort.Medium))!.Value;

    /// <summary>Lo que todavía se podía leer en el último pedido, sin tocar lo que se guarda para que la respuesta siga.</summary>
    private int RoomLeft()
    {
        var (messages, tools) = Provider.Requests.Last();
        return AssistantTechnicalLimits.MaxInputTokens - AssistantTurnRunner.RoomToContinue - (int)Weigh(messages, tools);
    }

    /// <summary>El pedido tal como lo arma el adaptador de verdad, sin que salga a ningún lado.</summary>
    internal static async Task<JsonDocument> SendAsync(IReadOnlyList<ChatMessage> messages, IReadOnlyList<AITool> tools)
    {
        var transport = new CapturedRequest();
        using var client = AnthropicChatClientBuilder.Build("isolated-room-key", "claude-sonnet-5-5", AssistantEffort.Medium, 2048,
            new HttpClient(transport));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetResponseAsync(messages, new ChatOptions { Tools = [.. tools] }, Ct));
        return JsonDocument.Parse(transport.Body!);
    }

    /// <summary>Los bytes de un pedido ya leído: cada texto como lo ve el proveedor, sin lo que se escapa para viajar.</summary>
    private static long Travels(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => 2 + value.EnumerateObject().Sum(field => Encoding.UTF8.GetByteCount(field.Name) + 4 + Travels(field.Value)),
        JsonValueKind.Array => 2 + value.EnumerateArray().Sum(item => 1 + Travels(item)),
        JsonValueKind.String => 2 + Encoding.UTF8.GetByteCount(value.GetString()!),
        _ => value.GetRawText().Length,
    };

    private sealed class CapturedRequest : HttpMessageHandler
    {
        internal string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("{}") };
        }
    }

    /// <summary>La lectura de roles con tanto peso como pida la prueba; sin pedirlo, la real.</summary>
    private sealed class WeighedRoles(RoleReadSource roles, Stage stage) : IReadCapabilitySource
    {
        public ResourceManager Texts => roles.Texts;
        public IReadOnlyList<ReadCapability> Capabilities => roles.Capabilities;

        public async Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct)
        {
            if (stage.RoleBytes is not { } bytes || capability.Key != RoleReadSource.Roles) return await roles.ExecuteAsync(capability, arguments, ct);
            var row = new { Name = "Rol pesado", Permissions = new string('x', bytes(arguments)) };
            return CapabilityValue.Of(row, new CapabilityAssistantProjection(new { Items = new[] { row }, Partial = false },
                [CapabilitySubject.Account(stage.NamedPersonId, "Lucía Fernández")]));
        }
    }

    /// <summary>
    /// Una organización con todos los módulos prendidos, veinte personas invitadas con sus roles (que dejan veinte cambios en Auditoría) y un
    /// formulario de cuarenta preguntas. Se arma una sola vez.
    /// </summary>
    public sealed class Stage : IAsyncLifetime
    {
        private Guid _companyId;

        internal AssistantTurnTestSession Session { get; private set; } = null!;
        internal Guid SalesRoleId { get; private set; }
        internal Guid FormId { get; private set; }
        internal Guid NamedPersonId => Session.Account.UserId;
        internal Func<CapabilityArguments, int>? RoleBytes { get; private set; }

        internal Action<Microsoft.AspNetCore.Hosting.IWebHostBuilder>? ConfigureModule { get; init; }

        public async ValueTask InitializeAsync()
        {
            Session = await AssistantTurnTestSession.CreateAsync("business", configure: builder =>
            {
                ConfigureModule?.Invoke(builder);
                builder.UseSetting("Assistant:Context:WritesEnabled", "true")
                    .UseSetting("Assistant:Authoring:HomeHandoffWritesEnabled", "true")
                    .UseSetting("Assistant:Authoring:ProviderModelId", "claude-sonnet-5-5");
                builder.ConfigureTestServices(services =>
                {
                    services.Replace(ServiceDescriptor.Singleton(QualifyEveryAction));
                    services.Remove(services.Single(row => row.ServiceType == typeof(IReadCapabilitySource) && row.ImplementationType == typeof(RoleReadSource)));
                    services.AddScoped<RoleReadSource>();
                    services.AddScoped<IReadCapabilitySource>(provider => new WeighedRoles(provider.GetRequiredService<RoleReadSource>(), this));
                });
            });
            Session.Provider.Release();
            await SaveAsync((services, _, _) =>
            {
                var tenantId = Session.TenantId!.Value;
                foreach (var module in services.GetRequiredService<IFeatureCatalog>().All
                    .Where(module => module.Scope != FeatureScope.Consumer && module.Key != AssistantFeature.Key))
                    services.GetRequiredService<ITenantFeatureRepository>().Add(
                        TenantFeature.Create(tenantId, module.Key, true, TenantFeatureSource.Manual, null).Value);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty, tenantId,
                    "Every module for the room fixture", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Task.CompletedTask;
            });
            _companyId = await OrganizationJourney.CreateCompanyAsync(Session.Client, "Grupo Delta Centro", AssistantTurnTestSession.Ct);
            var companyRoleId = Guid.Empty;
            await SaveAsync(async (_, db, ct) =>
            {
                await db.Users.Where(user => user.Id == NamedPersonId)
                    .ExecuteUpdateAsync(setters => setters.SetProperty(user => user.DisplayName, "Lucía Fernández"), ct);
                companyRoleId = await db.Roles.Where(role => role.Name == SystemRoles.CompanyAdmin).Select(role => role.Id).SingleAsync(ct);
                var sales = Role.Create("Vendedores", null, RoleScope.Organization, null, [Permissions.Users.Read]).Value;
                db.Add(sales);
                SalesRoleId = sales.Id;
                var form = FormDefinition.Create("Recepción de mercadería", "REC", FormAudience.Both, "Enviar",
                    [.. Enumerable.Range(1, 40).Select(number => new FormDraftQuestionInput(null, FormQuestionType.ShortText,
                        $"¿Cómo llegó la mercadería del pallet {number}?", null, number % 2 == 0, null, null, null, null, null, null, []))], []).Value;
                db.AddRange(form, FormDefinitionState.Create(form.Id));
                FormId = form.Id;
            });
            for (var number = 1; number <= 20; number++)
            {
                using var invited = await AccountJourney.PostAsync(Session.Client, "/api/users/invitations", new
                {
                    email = $"vendedor.{number.ToString(CultureInfo.InvariantCulture)}@ejemplo.com",
                    roleIds = new[] { SalesRoleId },
                    companies = new[] { new { companyId = _companyId, roleIds = new[] { companyRoleId } } },
                }, AssistantTurnTestSession.Ct);
                Assert.True(invited.StatusCode == HttpStatusCode.Created, await invited.Content.ReadAsStringAsync(AssistantTurnTestSession.Ct));
            }
        }

        public ValueTask DisposeAsync() => Session.DisposeAsync();

        internal Dictionary<string, object?> TwentyRowsOf(string tool) => tool switch
        {
            "org_audit" => [],
            "org_invitations" => new() { ["status"] = "Pending", ["page"] = 1, ["pageSize"] = 20 },
            "org_company_members" => new() { ["companyId"] = _companyId.ToString("D"), ["page"] = 1, ["pageSize"] = 20 },
            _ => new() { ["page"] = 1, ["pageSize"] = 20 },
        };

        /// <summary>Lo que pesa la lectura de roles según lo que se le pide, hasta soltarlo; también se sueltan los pasos que armó la prueba.</summary>
        internal IDisposable WeighRoles(Func<CapabilityArguments, int> bytes)
        {
            RoleBytes = bytes;
            return new Released(() =>
            {
                RoleBytes = null;
                (Session.Provider.ToolCycles, Session.Provider.ToolCallsPerRound) = (1, 1);
                (Session.Provider.ToolKeyAt, Session.Provider.ToolArgumentsAt) = (null, null);
            });
        }

        internal async Task<AssistantSseTestReader.Frame> AskAsync(AssistantConversationSummaryResponse chat, string? tool,
            Dictionary<string, object?>? arguments, object? from, string text = "¿Qué cambió esta semana?")
        {
            var provider = Session.Provider;
            (provider.ToolKey, provider.ToolArguments) = (tool, arguments ?? []);
            provider.Requests.Clear();
            provider.Sent.Clear();
            provider.ToolResults.Clear();
            var current = (await Session.HistoryAsync(chat.Id, AssistantTurnTestSession.Ct))!.Conversation;
            var body = JsonSerializer.Serialize(new { text, attachmentIds = Array.Empty<Guid>(), conversationVersion = current.Version, context = from });
            using var request = AssistantTurnTestSession.Request(HttpMethod.Post, Session.Path + $"/conversations/{chat.Id:D}/messages", body, Guid.NewGuid());
            using var response = await Session.OpenStreamAsync(request, AssistantTurnTestSession.Ct);
            using var stream = await AssistantSseTestReader.OpenAsync(response, AssistantTurnTestSession.Ct);
            return await stream.TerminalAsync(AssistantTurnTestSession.Ct);
        }

        internal async Task<AssistantMessage> LastReplyAsync(Guid conversationId)
        {
            using var scope = Session.Host.Services.CreateScope();
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(Session.TenantId!.Value);
            return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<AssistantMessage>().AsNoTracking()
                .Where(row => row.ConversationId == conversationId && row.Role == "Assistant").OrderByDescending(row => row.CreatedAtUtc)
                .FirstAsync(AssistantTurnTestSession.Ct);
        }

        internal Task WriteAsync(Guid conversationId, int messages, int length)
        {
            var nowUtc = Session.Host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            return SaveAsync((_, db, _) =>
            {
                db.AddRange(Enumerable.Range(1, messages).Select(number =>
                    AssistantMessage.Create(conversationId, "User", "Complete", new string('x', length), nowUtc.AddMinutes(-number))));
                return Task.CompletedTask;
            });
        }

        internal Task ChangeLanguageAsync(string language) =>
            SaveAsync(async (_, db, ct) =>
            {
                await db.Users.Where(row => row.Id == Session.Account.UserId)
                    .ExecuteUpdateAsync(update => update.SetProperty(row => row.Culture, language), ct);
            });

        private async Task SaveAsync(Func<IServiceProvider, ApplicationDbContext, CancellationToken, Task> write)
        {
            using var scope = Session.Host.Services.CreateScope();
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(Session.TenantId!.Value);
            var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                await write(services, services.GetRequiredService<ApplicationDbContext>(), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, AssistantTurnTestSession.Ct);
            Assert.True(saved.IsSuccess, saved.IsFailure ? saved.Error.Code : null);
        }

        // Todas las acciones programadas, con cada modelo del catálogo: hoy no se ofrece ninguna y, a medida que se califiquen, van a pesar.
        internal static AssistantActionQualifications QualifyEveryAction(IServiceProvider provider)
        {
            using var scope = provider.CreateScope();
            var actions = scope.ServiceProvider.GetServices<IAssistantActionSource>().SelectMany(source => source.Definitions).ToArray();
            return new([.. provider.GetRequiredService<IAssistantProviderCatalog>().InitialModels.SelectMany(model => actions.Select(action =>
                new AssistantActionQualification(action.Id, action.Version, model.ProviderModelId, new DateOnly(2026, 11, 26),
                    new Money(0.01m, CurrencyCode.Create("USD").Value))))]);
        }

        private sealed class Released(Action release) : IDisposable
        {
            public void Dispose() => release();
        }
    }
}
