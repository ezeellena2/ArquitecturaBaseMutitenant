using System.Globalization;
using System.Text.Json;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>
/// Los argumentos de una capacidad, ya validados contra el esquema de sus <see cref="CapabilityParameter"/> por
/// <c>CapabilityInvoker</c> con <see cref="IsValid"/>: por eso sus lectores no vuelven a validar.
/// </summary>
public sealed class CapabilityArguments(JsonElement json)
{
    /// <summary>El objeto JSON tal como llegó, que ya cumple el esquema.</summary>
    public JsonElement Json { get; } = json;
    public int Page => Number("page", 1);
    public int PageSize => Number("pageSize", CapabilityLimits.PageRows);
    public int Number(string key, int fallback) => Json.TryGetProperty(key, out var value) ? value.GetInt32() : fallback;
    public string? Text(string key) => Json.TryGetProperty(key, out var value) ? value.GetString()?.Trim() : null;
    public Guid? Id(string key) => Text(key) is { } value ? Guid.Parse(value) : null;
    public T? EnumValue<T>(string key) where T : struct, Enum => Text(key) is { } value ? Enum.Parse<T>(value) : null;
    public DateTime? Instant(string key) => Text(key) is { } value
        ? DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind).UtcDateTime : null;

    /// <summary>El id que nombra un pedido aunque el resto no cumpla el esquema; null si no está o no es un uuid.</summary>
    public static Guid? NamedId(JsonElement json, string key) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            && Guid.TryParse(value.GetString(), out var id) ? id : null;

    /// <summary>Si <paramref name="json"/> cumple el esquema que <see cref="CapabilitySchema.Of"/> arma con esos parámetros.</summary>
    public static bool IsValid(JsonElement json, IReadOnlyList<CapabilityParameter> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        if (json.ValueKind != JsonValueKind.Object) return false;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var field in json.EnumerateObject())
        {
            var parameter = parameters.SingleOrDefault(item => item.Name == field.Name);
            if (parameter is null || !names.Add(field.Name) || !IsValidValue(parameter, field.Value)) return false;
        }
        if (parameters.Any(parameter => parameter.Required && !names.Contains(parameter.Name))) return false;
        var arguments = new CapabilityArguments(json);
        return arguments.Instant("fromUtc") is not { } start || arguments.Instant("toUtc") is not { } end || start < end;
    }

    private static bool IsValidValue(CapabilityParameter parameter, JsonElement value)
    {
        if (parameter.Type == "integer")
            return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 1
                && (parameter.Name == "pageSize" ? number is CapabilityLimits.SmallPageRows or CapabilityLimits.PageRows : number <= CapabilityLimits.MaxInteger);
        if (value.ValueKind != JsonValueKind.String) return false;
        var text = value.GetString()!;
        if (parameter.Required && string.IsNullOrWhiteSpace(text)) return false;
        if (parameter.Values is { } options && !options.Contains(text, StringComparer.Ordinal)) return false;
        if (parameter.Type == "uuid" && (!Guid.TryParseExact(text, "D", out var id) || id == Guid.Empty)) return false;
        if (parameter.Type == "utc" && (!text.EndsWith('Z')
            || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out _))) return false;
        if (parameter.Type == "month" && (text.Length != 7 || text[4] != '-' || text.Where((_, i) => i != 4).Any(c => !char.IsAsciiDigit(c))
            || !DateOnly.TryParseExact(text + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))) return false;
        return text.Length <= CapabilitySchema.MaxLength(parameter);
    }
}
