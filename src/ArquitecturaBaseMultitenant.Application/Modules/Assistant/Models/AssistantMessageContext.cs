using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>Contexto de pantalla enviado con una consulta del Asistente: solo claves, identificadores y marcas booleanas.</summary>
public sealed record AssistantMessageContextInput(string? Screen, AssistantMessageContextRecordInput? Record = null,
    bool? Filtered = null, bool? Unsaved = null)
{
    public override string ToString() => "AssistantMessageContextInput { [REDACTED] }";
}

/// <summary>Identificador del registro que mostraba la pantalla al preguntar.</summary>
public sealed record AssistantMessageContextRecordInput(string? Type, string? Id, string? ParentId = null)
{
    public override string ToString() => "AssistantMessageContextRecordInput { [REDACTED] }";
}

/// <summary>Contexto de pantalla guardado en el mensaje de la persona.</summary>
public sealed record AssistantMessageContextResponse(string Screen,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AssistantMessageContextRecordResponse? Record = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Filtered = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Unsaved = null);

/// <summary>Tipo e identificador del registro referenciado en un mensaje de la persona.</summary>
public sealed record AssistantMessageContextRecordResponse(string Type, string Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ParentId = null);

/// <summary>Enlace «Ver…» armado por el servidor para una lectura usada en la respuesta; <c>Path</c> va solo si sigue autorizada.</summary>
public sealed record AssistantMessageSourceResponse(string Screen, string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Path = null);

/// <summary>Opción tocable propuesta por el Asistente para desambiguar o elegir una empresa o registro.</summary>
public sealed record AssistantMessageChoiceResponse(string Id, string Label);

/// <summary>Fuente de pantalla persistida en <c>ContextJson</c> de una respuesta del Asistente (solo claves e identificadores).</summary>
public sealed record AssistantStoredSource(string Screen,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Id = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ParentId = null);

/// <summary>Datos persistidos en <c>ContextJson</c> de una respuesta del Asistente: fuentes, consultas usadas y opciones.</summary>
public sealed record AssistantStoredReplyContext(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AssistantStoredSource>? Sources = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Queries = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AssistantMessageChoiceResponse>? Choices = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ChoiceQuery = null);

/// <summary>Lectura, escritura y mezcla acotada a 2 KiB de <see cref="AssistantMessageBase.ContextJson"/>.</summary>
public static class AssistantMessageContextStorage
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static string SerializeUser(AssistantMessageContextResponse context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return JsonSerializer.Serialize(context, Json);
    }

    public static AssistantMessageContextResponse? TryReadUser(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var value = JsonSerializer.Deserialize<AssistantMessageContextResponse>(json, Json);
            return string.IsNullOrWhiteSpace(value?.Screen) ? null : value;
        }
        catch (JsonException) { return null; }
    }

    public static AssistantStoredReplyContext? TryReadReply(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<AssistantStoredReplyContext>(json, Json);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Agrega una fuente, consulta usada y/u opciones al <c>ContextJson</c> de la respuesta respetando los topes y los 2 KiB.</summary>
    public static string? MergeReply(string? existingJson, AssistantStoredSource? source, string? queryKey,
        IReadOnlyList<AssistantMessageChoiceResponse>? choices)
    {
        var current = TryReadReply(existingJson);
        var sources = new List<AssistantStoredSource>(current?.Sources ?? []);
        if (source is not null && !string.IsNullOrWhiteSpace(source.Screen)
            && sources.Count < AssistantTechnicalLimits.MaxMessageSources
            && !sources.Any(item => string.Equals(item.Screen, source.Screen, StringComparison.Ordinal)
                && string.Equals(item.Id, source.Id, StringComparison.Ordinal)
                && string.Equals(item.ParentId, source.ParentId, StringComparison.Ordinal)))
        {
            sources.Add(source);
        }

        var queries = new List<string>(current?.Queries ?? []);
        if (!string.IsNullOrWhiteSpace(queryKey)
            && queries.Count < AssistantTechnicalLimits.MaxContextQueries
            && !queries.Contains(queryKey, StringComparer.Ordinal))
        {
            queries.Add(queryKey);
        }

        var finalChoices = choices is { Count: > 0 }
            ? choices.Take(AssistantTechnicalLimits.MaxMessageChoices).ToArray()
            : current?.Choices;

        if (sources.Count == 0 && queries.Count == 0 && finalChoices is not { Count: > 0 })
            return existingJson;

        var merged = new AssistantStoredReplyContext(
            sources.Count > 0 ? sources : null,
            queries.Count > 0 ? queries : null,
            finalChoices is { Count: > 0 } ? finalChoices : null,
            choices is { Count: > 0 } ? queryKey : current?.ChoiceQuery);
        return SerializeReply(merged, existingJson);
    }

    private static string? SerializeReply(AssistantStoredReplyContext merged, string? existingJson)
    {
        var serialized = JsonSerializer.Serialize(merged, Json);
        if (Encoding.UTF8.GetByteCount(serialized) <= AssistantMessageBase.MaxContextJsonBytes)
            return serialized;

        // Al reabrir se autorizan los identificadores y se releen los nombres vigentes. Las etiquetas
        // largas no deben dejar la pregunta de empresa sin opciones ni perder la consulta que las autoriza.
        if (merged.ChoiceQuery is not null && merged.Choices is { Count: > 0 } pending)
        {
            var compact = merged with { Choices = pending.Select(choice => choice with { Label = string.Empty }).ToArray() };
            var encoded = JsonSerializer.Serialize(compact, Json);
            if (Encoding.UTF8.GetByteCount(encoded) <= AssistantMessageBase.MaxContextJsonBytes)
                return encoded;
        }

        var withoutChoices = merged with { Choices = null, ChoiceQuery = null };
        var fallback = JsonSerializer.Serialize(withoutChoices, Json);
        return Encoding.UTF8.GetByteCount(fallback) <= AssistantMessageBase.MaxContextJsonBytes
            ? fallback
            : existingJson;
    }
}
