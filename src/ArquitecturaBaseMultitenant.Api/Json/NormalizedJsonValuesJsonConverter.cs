using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Text;

namespace ArquitecturaBaseMultitenant.Api.Json;

/// <summary>
/// Limpia los textos de un mapa de valores de entrada por identidad, como los valores de los campos de una opción de un catálogo
/// (E13): cada texto como <see cref="NormalizedStringJsonConverter"/>, sin espacios a los lados, en NFC y sin controles ni invisibles
/// peligrosos. Un texto que queda vacío pasa a <c>""</c>, no a <c>null</c>: en el delta, <c>null</c> limpia el valor y <c>""</c> es un
/// texto vacío, que «Obligatorio» no acepta. Un sí/no, un <c>null</c> o cualquier otro valor queda como vino.
/// </summary>
internal sealed class NormalizedJsonValuesJsonConverter : JsonConverter<IReadOnlyDictionary<Guid, JsonElement?>>
{
    public override IReadOnlyDictionary<Guid, JsonElement?>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("An object of values was expected.");
        var values = new Dictionary<Guid, JsonElement?>();
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName || !Guid.TryParse(reader.GetString(), out var key))
                throw new JsonException("Each value goes by an identity.");
            reader.Read();
            var value = JsonElement.ParseValue(ref reader);
            values[key] = value.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => JsonSerializer.SerializeToElement(TextNormalizer.Clean(value.GetString()) ?? string.Empty),
                _ => value,
            };
        }

        return values;
    }

    public override void Write(Utf8JsonWriter writer, IReadOnlyDictionary<Guid, JsonElement?> value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(value);
        writer.WriteStartObject();
        foreach (var (key, element) in value)
        {
            writer.WritePropertyName(key.ToString("D"));
            if (element is { } present) present.WriteTo(writer);
            else writer.WriteNullValue();
        }

        writer.WriteEndObject();
    }
}
