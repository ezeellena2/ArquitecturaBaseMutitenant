using System.Text.Json;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// El contrato versionado es el mismo en Windows y en Linux (KAN-164): ningún texto de <c>docs/contracts/openapi.json</c> lleva
/// <c>\r</c>. Los textos salen de los comentarios XML con el salto de renglón del archivo fuente, y el CI compila en Linux y compara
/// el contrato que genera con el commiteado.
/// </summary>
public sealed class OpenApiLineEndingsTests
{
    [Fact]
    public void No_text_of_the_versioned_contract_carries_a_carriage_return()
    {
        using var openApi = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath, "docs", "contracts", "openapi.json")));

        var withCarriageReturn = new List<string>();
        Collect(openApi.RootElement, "$", withCarriageReturn);

        Assert.True(withCarriageReturn.Count == 0,
            $"Textos con \\r en docs/contracts/openapi.json ({withCarriageReturn.Count}):\n" + string.Join('\n', withCarriageReturn.Take(20)));
    }

    private static void Collect(JsonElement element, string path, List<string> found)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject()) Collect(property.Value, $"{path}.{property.Name}", found);
                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray()) Collect(item, $"{path}[{index++}]", found);
                break;
            case JsonValueKind.String when element.GetString()!.Contains('\r', StringComparison.Ordinal):
                found.Add(path);
                break;
        }
    }
}
