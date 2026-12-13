using System.Text.Json;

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

    private static (bool Incoming, string Text) In(string text) => (true, text);

    private static (bool Incoming, string Text) Out(string text) => (false, text);

    private static string? Reply(string? presentation, params (bool Incoming, string Text)[] messages)
    {
        var prompt = JsonSerializer.Serialize(new
        {
            profile = presentation is null ? null : new { name = "Asistente", presentation },
            messages = messages.Select(message => new { isIncoming = message.Incoming, text = message.Text }),
        });
        using var reply = JsonDocument.Parse(RecorridoChannelProvider.ReplyTo(prompt));
        return reply.RootElement.GetProperty("actions")[0].GetProperty("reply").GetString();
    }
}
