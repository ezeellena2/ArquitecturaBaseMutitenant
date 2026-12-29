using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;

public sealed class RecorridoChannelProviderTests
{
    private const string Prior = "Hola, mi referencia de prueba es FICHA24.";
    private const string SupportReply = "Soporte registró la referencia FICHA24.";
    private const string Next = "E24:ventas. ¿Podés retomar la referencia anterior?";
    private const string WrongProfile = "El perfil del asistente no corresponde a este equipo.";
    private const string Support = "Atiende Soporte (E24:perfil-soporte).";
    private const string Sales = "Atiende Ventas (E24:perfil-ventas).";
    private const string Primary = "Atiende el principal (E24:perfil-principal).";

    [Fact]
    public void The_sales_fixture_continues_only_with_the_reference_and_the_support_reply_in_the_same_history()
    {
        Assert.Equal("Ventas retomó la referencia FICHA24.", Reply(Sales, In(Prior), In("Consultar un pedido"), Out(SupportReply), In(Next)));
        Assert.Equal("Falta la referencia del intercambio anterior.", Reply(Sales, In(Next)));
        // Un prompt que pierde las salidas del historial (solo lo que escribió la persona) no retoma.
        Assert.Equal("Falta la referencia del intercambio anterior.", Reply(Sales, In(Prior), In("Consultar un pedido"), In(Next)));
        Assert.Equal("Falta la referencia del intercambio anterior.", Reply(Sales, In("Consultar un pedido"), Out(SupportReply), In(Next)));
        Assert.Equal(SupportReply, Reply(Support, In(Prior), In("Consultar un pedido")));
        Assert.Equal(SupportReply, Reply(Support, In(Prior), In("Consultar un pedido"), In("¿Dónde está mi pedido?")));
        Assert.Equal("Sí, hacemos envíos a Córdoba.", Reply(null, In("¿Hacen envíos a Córdoba?")));
    }

    [Fact]
    public void Each_e24_reply_requires_the_profile_of_the_assistant_that_answers()
    {
        Assert.Equal(WrongProfile, Reply(Primary, In(Prior), In("Consultar un pedido")));
        Assert.Equal(WrongProfile, Reply(Support, In(Prior), Out(SupportReply), In(Next)));
        Assert.Equal(WrongProfile, Reply(null, In(Prior), Out(SupportReply), In(Next)));
        Assert.Equal("Ventas vuelve a atender el chat.", Reply(Sales, In("E24:devuelto. Sigo con mi consulta.")));
        Assert.Equal(WrongProfile, Reply(Primary, In("E24:devuelto. Sigo con mi consulta.")));
        Assert.Equal("El asistente principal recibió la consulta.", Reply(Primary, In("E24:principal. Consulta.")));
        Assert.Equal(WrongProfile, Reply(Sales, In("E24:principal. Consulta.")));
        Assert.Equal("El asistente principal atiende mientras no elegís un equipo.", Reply(Primary, In("E24:menu-libre. Hola.")));
        Assert.Equal(WrongProfile, Reply(Support, In("E24:menu-libre. Hola.")));
        Assert.Equal("El asistente principal sigue atendiendo al equipo.", Reply(Primary, In("E24:baja. ¿Sigo?")));
        Assert.Equal(WrongProfile, Reply(Sales, In("E24:baja. ¿Sigo?")));
    }

    [Theory]
    [InlineData("E23:desconocido. ¿Pueden confirmar el valor de un repuesto nuevo?")]
    [InlineData("¿Cuánto cuesta el envío a Salta?")]
    public void A_missing_price_is_left_to_the_resolver_without_a_handoff(string question)
    {
        var action = Assert.Single(MenuActions(question));
        Assert.Equal("AnswerFromKnowledge", action.GetProperty("kind").GetString());
        Assert.Equal(JsonValueKind.Null, action.GetProperty("reply").ValueKind);
    }

    [Theory]
    [InlineData("09:00", "13:00")]
    [InlineData("14:00", "18:00")]
    public void A_double_question_uses_only_this_turn_saturday_hours_and_leaves_sales_unanswered(string from, string to)
    {
        var days = Enumerable.Repeat(new ConversationKnowledgeDay(ConversationBusinessDayState.Unknown, []), 7).ToArray();
        days[5] = new(ConversationBusinessDayState.Open, [new(from, to, false)]);
        var hours = new ConversationKnowledgeHours(days, []);
        var single = Assert.Single(MenuActions("¿Abren el sábado?", hours));
        Assert.Equal($"{from} – {to}", single.GetProperty("reply").GetString());
        var pair = MenuActions("¿Abren el sábado? ¿Cuánto vendimos?", hours);
        Assert.Equal(2, pair.Length);
        Assert.All(pair, action => Assert.Equal("AnswerFromKnowledge", action.GetProperty("kind").GetString()));
        Assert.Equal(single.GetRawText(), pair[0].GetRawText());
        Assert.Equal(JsonValueKind.Null, pair[1].GetProperty("reply").ValueKind);
        Assert.Equal(JsonValueKind.Null, Assert.Single(MenuActions("¿Abren el sábado?")).GetProperty("reply").ValueKind);
    }

    [Fact]
    public async Task Only_the_current_failure_request_reports_an_unavailable_simulated_provider()
    {
        var environment = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = "Testing",
            DisableDefaults = true,
        }).Environment;
        var provider = new RecorridoChannelProvider(environment);
        var ct = TestContext.Current.CancellationToken;
        using var client = (await provider.OpenAsync(new(AssistantMode.PlatformKey, Guid.NewGuid(),
            RecorridoChannelProvider.ModelId, AssistantEffort.Low), ct)).Value;
        const string failure = "T23:falla. ¿Cuánto cuesta el envío a Salta?";
        foreach (var current in new[] { failure, "¿Cuánto cuesta el envío a Salta?" })
        {
            var prompt = JsonSerializer.Serialize(new
            {
                messages = new[]
            {
                new { isIncoming = true, text = failure }, new { isIncoming = true, text = current },
                new { isIncoming = false, text = "Otra salida" },
            }
            });
            var result = await provider.InvokeAsync(client, [new ChatMessage(ChatRole.System, "Testing"), new ChatMessage(ChatRole.User, prompt)], ct);
            Assert.Equal(current == failure ? AssistantErrors.ProviderUnavailableCode : null, result.FailureCode);
            Assert.Equal(current == failure, result.Text is null);
            Assert.Equal(current == failure, result.Usage is null);
        }
    }

    private static JsonElement[] MenuActions(string question, ConversationKnowledgeHours? hours = null)
    {
        var prompt = JsonSerializer.Serialize(new
        {
            confirmedBusinessInformation = new { hours },
            messages = new[] { new { isIncoming = true, text = question } },
        }, AssistantChannelTurnBuilder.Json);
        using var response = JsonDocument.Parse(RecorridoChannelProvider.ReplyTo(prompt)!);
        return response.RootElement.GetProperty("actions").EnumerateArray().Select(action => action.Clone()).ToArray();
    }

    private static (bool Incoming, string Text) In(string text) => (true, text);

    private static (bool Incoming, string Text) Out(string text) => (false, text);

    private static string? Reply(string? presentation, params (bool Incoming, string Text)[] messages)
    {
        var prompt = JsonSerializer.Serialize(new
        {
            profile = presentation is null ? null : new { name = "Asistente", presentation },
            messages = messages.Select(message => new { isIncoming = message.Incoming, text = message.Text }),
        });
        using var reply = JsonDocument.Parse(RecorridoChannelProvider.ReplyTo(prompt)!);
        return reply.RootElement.GetProperty("actions")[0].GetProperty("reply").GetString();
    }
}
