using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Application.Common.Text;

/// <summary>Limpia texto recibido antes de persistirlo: quita controles y caracteres invisibles peligrosos, normaliza Unicode y compacta espacios de nombres.</summary>
public static class TextNormalizer
{
    public static string? Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var builder = new StringBuilder(text.Length);
        Span<char> utf16 = stackalloc char[2];

        foreach (var rune in text.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (rune.Value is not ('\n' or '\t') &&
                (category == UnicodeCategory.Control || IsUnsafeInvisible(rune.Value)))
            {
                continue;
            }

            builder.Append(utf16[..rune.EncodeToUtf16(utf16)]);
        }

        var cleaned = builder.ToString().Normalize(NormalizationForm.FormC).Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>
    /// Limpia cada texto de un valor JSON, a cualquier profundidad, como <see cref="Clean"/>: lo que escribe el modelo en una
    /// propuesta del asistente entra igual que un pedido HTTP. Un texto que queda vacío pasa a <c>""</c> y no a <c>null</c>, que en
    /// un delta limpia el valor; los nombres de las propiedades, los números, los sí/no y los <c>null</c> quedan como vinieron.
    /// </summary>
    public static JsonElement CleanJson(JsonElement value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer)) WriteClean(writer, value);
        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    /// <summary>Corta en <paramref name="maxLength"/> unidades UTF-16 sin partir un carácter de dos mitades (un emoji, por ejemplo).</summary>
    public static string? Truncate(string? text, int maxLength)
    {
        if (text is null || text.Length <= maxLength)
        {
            return text;
        }

        var length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
        return text[..length];
    }

    public static string? CleanName(string? text)
    {
        var cleaned = Clean(text);
        if (cleaned is null)
        {
            return null;
        }

        var builder = new StringBuilder(cleaned.Length);
        var pendingSpace = false;
        Span<char> utf16 = stackalloc char[2];

        foreach (var rune in cleaned.EnumerateRunes())
        {
            if (Rune.IsWhiteSpace(rune))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(utf16[..rune.EncodeToUtf16(utf16)]);
        }

        return builder.ToString();
    }

    private static void WriteClean(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                writer.WriteStringValue(Clean(value.GetString()) ?? string.Empty);
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray()) WriteClean(writer, item);
                writer.WriteEndArray();
                break;
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject())
                {
                    writer.WritePropertyName(property.Name);
                    WriteClean(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    private static bool IsUnsafeInvisible(int scalar) => scalar switch
    {
        0x00AD or 0x061C or 0x200B or 0x200E or 0x200F or 0x2060 or 0xFEFF => true,
        >= 0x202A and <= 0x202E => true,
        >= 0x2066 and <= 0x2069 => true,
        _ => false
    };
}
