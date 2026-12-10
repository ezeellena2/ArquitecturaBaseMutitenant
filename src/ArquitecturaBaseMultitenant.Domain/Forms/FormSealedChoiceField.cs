using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Un campo activo de una opción de catálogo a mano sellado en <see cref="FormRecordStoredValue.ChoiceFields"/> al capturar una respuesta
/// (E14, §3 y T22): conserva identidad, clave, nombre, tipo y valor canónico (o el texto de la opción fuente en «De un catálogo»),
/// así editar el catálogo después no cambia lo respondido. Desde la E16 sella también su papel (<see cref="Role"/>), que no se escribe
/// si es <see cref="FormCatalogFieldRole.Data"/>: una respuesta de antes se lee como dato.
/// </summary>
public sealed record FormSealedChoiceField(Guid Id, string Key, string Name, FormCatalogFieldType Type, JsonElement Value,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] FormCatalogFieldRole Role = FormCatalogFieldRole.Data)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(IReadOnlyList<FormSealedChoiceField> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return JsonSerializer.Serialize(fields, JsonOptions);
    }

    public static IReadOnlyList<FormSealedChoiceField> ListFromJson(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<FormSealedChoiceField>>(json, JsonOptions) ?? [];

    public override string ToString() => nameof(FormSealedChoiceField);
}
