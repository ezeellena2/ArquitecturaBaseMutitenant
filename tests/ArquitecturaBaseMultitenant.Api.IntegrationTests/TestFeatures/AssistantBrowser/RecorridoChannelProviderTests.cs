using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantBrowser;

public sealed class RecorridoChannelProviderTests
{
    [Fact]
    public void The_sales_fixture_can_continue_only_with_the_support_reference_in_the_same_history()
    {
        const string prior = "Hola, mi referencia de prueba es FICHA24.";
        const string next = "E24:ventas. ¿Podés retomar la referencia anterior?";

        Assert.Equal("Ventas retomó la referencia FICHA24.", Reply([prior, "Consultar un pedido", next]));
        Assert.Equal("Falta la referencia del intercambio anterior.", Reply([next]));
        Assert.Equal("Soporte registró la referencia FICHA24.", Reply([prior, "Consultar un pedido"]));
        Assert.Equal("Soporte registró la referencia FICHA24.", Reply([prior, "Consultar un pedido", "¿Dónde está mi pedido?"]));
        Assert.Equal("Sí, hacemos envíos a Córdoba.", Reply(["¿Hacen envíos a Córdoba?"]));
    }

    private static string? Reply(string[] messages)
    {
        var prompt = JsonSerializer.Serialize(new { messages = messages.Select(text => new { isIncoming = true, text }) });
        using var reply = JsonDocument.Parse(RecorridoChannelProvider.ReplyTo(prompt));
        return reply.RootElement.GetProperty("actions")[0].GetProperty("reply").GetString();
    }
}
