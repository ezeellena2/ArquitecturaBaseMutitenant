using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Lectura, comparación y clasificación compartida de los valores JSON guardados en <c>FieldValuesJson</c> de una opción de
/// Forms: extracción segura de identidad de opción, detección de valor vacío, comparación lógica de valores y clave comparable
/// para campos únicos.
/// </summary>
public static class FormCatalogFieldValues
{
    /// <summary>La identidad de opción guardada en <paramref name="value"/> si es un <see cref="Guid"/> no vacío; si no, <c>null</c>.</summary>
    public static Guid? OptionIdOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var id) && id != Guid.Empty ? id : null;

    /// <summary>La identidad de opción guardada en el mapa <paramref name="values"/> bajo <paramref name="key"/>.</summary>
    public static Guid? StoredOptionId<TKey>(IReadOnlyDictionary<TKey, JsonElement> values, TKey key) where TKey : notnull =>
        values.TryGetValue(key, out var value) ? OptionIdOf(value) : null;

    /// <summary>Sin valor: ausente, <c>null</c>, sin definir o un texto vacío / solo espacios.</summary>
    public static bool IsBlank(JsonElement? value) =>
        value is not { } present
        || present.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
        || (present.ValueKind == JsonValueKind.String && present.GetString()!.Trim().Length == 0);

    /// <summary>Dos valores iguales por lo que dicen, no por cómo se escribió o escapó su JSON.</summary>
    public static bool SameValue(JsonElement? before, JsonElement? after) => (before, after) switch
    {
        (null, null) => true,
        ({ } left, { } right) when left.ValueKind == right.ValueKind => left.ValueKind switch
        {
            JsonValueKind.String => string.Equals(left.GetString(), right.GetString(), StringComparison.Ordinal),
            JsonValueKind.True or JsonValueKind.False or JsonValueKind.Null or JsonValueKind.Undefined => true,
            _ => string.Equals(left.GetRawText(), right.GetRawText(), StringComparison.Ordinal),
        },
        _ => false,
    };

    /// <summary>El valor como se compara para «Único»: el texto sin espacios en los extremos y en mayúsculas; vacío no cuenta.</summary>
    public static string? UniqueKeyOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String when value.GetString()!.Trim() is { Length: > 0 } text => text.ToUpperInvariant(),
        JsonValueKind.True => bool.TrueString.ToUpperInvariant(),
        JsonValueKind.False => bool.FalseString.ToUpperInvariant(),
        _ => null,
    };
}
