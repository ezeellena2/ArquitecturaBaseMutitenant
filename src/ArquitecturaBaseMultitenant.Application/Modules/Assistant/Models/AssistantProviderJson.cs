using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>
/// Escribe los datos que lee el modelo. Cada byte se cuenta como un token, así que los acentos van tal cual, y no como <c>\u00F3</c>, y
/// los campos vacíos de cada elemento de una lista no van. Lo que se guarda usa <see cref="AssistantTurnJson"/>.
/// </summary>
public static class AssistantProviderJson
{
    public static JsonSerializerOptions Options { get; } = new(AssistantTurnJson.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Serialize(object data) => ToNode(data)!.ToJsonString(Options);

    /// <summary>Los mismos datos, para ponerlos adentro de otros.</summary>
    public static JsonNode? ToNode(object data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var node = JsonSerializer.SerializeToNode(data, data.GetType(), Options);
        DropEmptyItemFields(node);
        return node;
    }

    // Los campos vacíos del propio registro quedan, porque «sin dato» también contesta; los de cada fila se repetían en cada llamada.
    private static void DropEmptyItemFields(JsonNode? node, bool isItem = false)
    {
        if (node is JsonArray items)
            foreach (var item in items) DropEmptyItemFields(item, isItem: true);
        if (node is not JsonObject fields) return;
        foreach (var (name, value) in fields.ToArray())
            if (value is not null) DropEmptyItemFields(value, isItem);
            else if (isItem) fields.Remove(name);
    }
}
