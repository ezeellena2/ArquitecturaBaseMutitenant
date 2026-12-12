using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Text;

namespace ArquitecturaBaseMultitenant.Api.Json;

/// <summary>Limpia todo string de entrada antes de entregarlo al contrato HTTP.</summary>
internal class NormalizedStringJsonConverter(bool preserveExplicitEmpty = false) : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null) return null;
        var text = reader.GetString();
        return preserveExplicitEmpty && text is { Length: 0 } ? string.Empty : TextNormalizer.Clean(text);
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}

/// <summary>Una cadena vacía explícita ordena limpiar un campo; null y los demás textos siguen la normalización común.</summary>
internal sealed class NormalizedClearableStringJsonConverter : NormalizedStringJsonConverter
{
    public NormalizedClearableStringJsonConverter() : base(preserveExplicitEmpty: true) { }
}
