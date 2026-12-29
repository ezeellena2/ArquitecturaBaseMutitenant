using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>El motor ofrece la marca de la organización y devuelve una simulación sin cambiar la versión leída.</summary>
public sealed class OrganizationBrandTurnTests(AssistantTurnRoomTests.Stage stage) : IClassFixture<AssistantTurnRoomTests.Stage>
{
    [Theory]
    [InlineData("es-AR", "¿Qué colores tenemos?", "¿Cómo quedan los botones amarillos?")]
    [InlineData("en-US", "What are our brand colors?", "What would yellow buttons look like?")]
    public async Task Reading_after_a_preview_still_returns_the_saved_brand(string language, string read, string preview)
    {
        await stage.ChangeLanguageAsync(language);
        var before = await AskAsync(read, "org_brand", []);
        var sample = await AskAsync(preview, "org_brand_preview", new() { ["primary"] = "#FFD400" });
        var after = await AskAsync(read, "org_brand", []);

        Assert.Equal("#FFD400", sample.GetProperty("colors").GetProperty("primary").GetString());
        Assert.NotEmpty(sample.GetProperty("adjustments").EnumerateArray());
        Assert.Equal(before.GetProperty("version").GetUInt32(), sample.GetProperty("version").GetUInt32());
        Assert.True(JsonElement.DeepEquals(before, after));
    }

    private async Task<JsonElement> AskAsync(string question, string tool, Dictionary<string, object?> arguments)
    {
        var session = stage.Session;
        var turn = await stage.AskAsync(await session.ConversationAsync(), tool, arguments, new { screen = "business.brand" }, question);
        Assert.Equal("done", turn.Event);
        Assert.Contains(session.Provider.Requests.First().Tools, offered => offered.Name == tool);
        using var result = JsonDocument.Parse(Assert.Single(session.Provider.ToolResults));
        return result.RootElement.GetProperty("data").Clone();
    }
}
