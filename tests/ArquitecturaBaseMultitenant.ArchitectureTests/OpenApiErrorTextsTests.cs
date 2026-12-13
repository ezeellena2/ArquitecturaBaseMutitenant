using System.Text.Json;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Cada error que documenta <c>docs/contracts/openapi.json</c> muestra su texto, en es y en, y nunca su código. Los contribuyentes
/// del contrato buscan el texto en los resources y, si no lo encuentran, ponen el código sin avisar: pasó cuando los textos del
/// Asistente se mudaron de <c>Errors.resx</c> a <c>AssistantTexts.resx</c> y el contribuyente de WhatsApp los buscaba solo en los suyos.
/// </summary>
public sealed class OpenApiErrorTextsTests
{
    [Fact]
    public void Every_documented_error_shows_its_text_and_never_its_code()
    {
        using var openApi = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));

        var withoutText = new List<string>();
        Collect(openApi.RootElement, "$", withoutText);

        Assert.True(withoutText.Count == 0,
            $"Errores con el código en lugar del texto en docs/contracts/openapi.json ({withoutText.Count}); falta el texto en los resources "
            + "que busca su contribuyente:\n" + string.Join('\n', withoutText.Take(20)));
    }

    private static void Collect(JsonElement element, string path, List<string> found)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                if (element.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String)
                    foreach (var text in new[] { "detail", "es", "en" })
                        if (element.TryGetProperty(text, out var value) && value.ValueKind == JsonValueKind.String
                            && value.GetString() == code.GetString())
                            found.Add($"{path}.{text} = {code.GetString()}");
                foreach (var property in element.EnumerateObject()) Collect(property.Value, $"{path}.{property.Name}", found);
                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray()) Collect(item, $"{path}[{index++}]", found);
                break;
        }
    }
}
