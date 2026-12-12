using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>El JSON de un borrador o una versión de la biblioteca. Las claves se ordenan para que jsonb no cambie el sello.</summary>
public sealed class FormTemplatePackage
{
    private FormTemplatePackage(string name, byte[] json)
    {
        Name = name;
        Json = Encoding.UTF8.GetString(json);
        ContentHash = Convert.ToHexStringLower(SHA256.HashData(json));
    }

    public string Name { get; }
    public string Json { get; }
    public string ContentHash { get; }

    public static FormTemplatePackage Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format)
            || format.ValueKind != JsonValueKind.Number || !format.TryGetInt32(out var value) || value != FormTemplateLimits.Format)
            throw new ArgumentException("The form template package format is unsupported.", nameof(json));

        var name = root.TryGetProperty("name", out var label) && label.ValueKind == JsonValueKind.String
            ? label.GetString()!.Trim() : string.Empty;
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer)) WriteCanonical(writer, root);
        return new FormTemplatePackage(name, buffer.ToArray());
    }

    internal static FormTemplatePackage Empty(string name) =>
        Read(JsonSerializer.Serialize(new
        {
            format = FormTemplateLimits.Format,
            name,
            suggestedPrefix = FormDefinition.SuggestPrefix(name),
            audience = FormAudience.Employees,
            questions = Array.Empty<object>(),
            titles = Array.Empty<object>(),
            catalogs = Array.Empty<object>(),
            rules = Array.Empty<object>(),
        }, FormDraft.JsonOptions));

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in element.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    WriteCanonical(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in element.EnumerateArray()) WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            case JsonValueKind.Number when element.TryGetDecimal(out var number):
                writer.WriteRawValue(FormCatalogValueText.Number(number));
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }
}
