using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Comprueba una respuesta real contra <c>docs/contracts/mcp-views.json</c>, con lo que ese esquema usa para la forma: tipos, listas
/// cerradas, obligatorios y campos de más. El front lee el mismo archivo.
/// </summary>
internal static class McpViewSchema
{
    internal static JsonElement Root { get; } = Load();

    internal static void AssertValid(JsonElement view)
    {
        var problems = new List<string>();
        var branches = Root.GetProperty("oneOf").EnumerateArray().Where(branch => Accepts(branch.GetProperty("properties").GetProperty("state"), view.GetProperty("state"))).ToArray();
        var branch = Assert.Single(branches);
        Check(Root.GetProperty("properties").GetProperty("viewVersion"), view.GetProperty("viewVersion"), "viewVersion", problems);
        var declared = branch.GetProperty("properties");
        // «unconfirmed» no obliga a nada.
        if (branch.TryGetProperty("required", out var obligatory))
            foreach (var required in obligatory.EnumerateArray())
                if (!view.TryGetProperty(required.GetString()!, out _)) problems.Add($"falta {required}");
        foreach (var property in view.EnumerateObject().Where(property => property.Name != "viewVersion"))
            if (declared.TryGetProperty(property.Name, out var schema)) Check(schema, property.Value, property.Name, problems);
            else problems.Add($"sobra {property.Name}");
        Assert.True(problems.Count == 0, string.Join("; ", problems) + "\n" + view.GetRawText());
    }

    private static bool Accepts(JsonElement schema, JsonElement value)
    {
        var problems = new List<string>();
        Check(schema, value, "", problems);
        return problems.Count == 0;
    }

    private static void Check(JsonElement schema, JsonElement value, string path, List<string> problems)
    {
        if (schema.TryGetProperty("$ref", out var reference))
        {
            Check(Root.GetProperty("$defs").GetProperty(reference.GetString()!["#/$defs/".Length..]), value, path, problems);
            return;
        }
        if (schema.TryGetProperty("const", out var constant) && !JsonElement.DeepEquals(constant, value)) problems.Add($"{path}: se esperaba {constant}");
        if (schema.TryGetProperty("enum", out var options) && !options.EnumerateArray().Any(option => JsonElement.DeepEquals(option, value))) problems.Add($"{path}: {value} no está en la lista");
        if (schema.TryGetProperty("oneOf", out var choices) && !choices.EnumerateArray().Any(choice => Accepts(choice, value))) problems.Add($"{path}: {value} no cumple ninguna forma");
        if (schema.TryGetProperty("type", out var type))
        {
            string[] types = type.ValueKind == JsonValueKind.Array ? [.. type.EnumerateArray().Select(item => item.GetString()!)] : [type.GetString()!];
            if (!types.Any(name => IsOf(name, value))) problems.Add($"{path}: no es {string.Join("/", types)}");
        }
        if (schema.TryGetProperty("minLength", out var minimum) && value.ValueKind == JsonValueKind.String && value.GetString()!.Length < minimum.GetInt32()) problems.Add($"{path}: vacío");
        if (value.ValueKind == JsonValueKind.Array && schema.TryGetProperty("items", out var items))
            foreach (var item in value.EnumerateArray()) Check(items, item, path + "[]", problems);
        if (value.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties)) CheckObject(schema, properties, value, path, problems);
    }

    private static void CheckObject(JsonElement schema, JsonElement properties, JsonElement value, string path, List<string> problems)
    {
        if (schema.TryGetProperty("required", out var required))
            foreach (var name in required.EnumerateArray())
                if (!value.TryGetProperty(name.GetString()!, out _)) problems.Add($"{path}: falta {name}");
        foreach (var property in value.EnumerateObject())
            if (properties.TryGetProperty(property.Name, out var declared)) Check(declared, property.Value, $"{path}.{property.Name}", problems);
            else if (schema.TryGetProperty("additionalProperties", out var extra) && extra.ValueKind == JsonValueKind.False) problems.Add($"{path}: sobra {property.Name}");
    }

    private static bool IsOf(string type, JsonElement value) => type switch
    {
        "string" => value.ValueKind == JsonValueKind.String,
        "integer" => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
        "number" => value.ValueKind == JsonValueKind.Number,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        "array" => value.ValueKind == JsonValueKind.Array,
        "object" => value.ValueKind == JsonValueKind.Object,
        _ => false,
    };

    private static JsonElement Load()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx"))) directory = directory.Parent;
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "docs", "contracts", "mcp-views.json")));
        return document.RootElement.Clone();
    }
}
