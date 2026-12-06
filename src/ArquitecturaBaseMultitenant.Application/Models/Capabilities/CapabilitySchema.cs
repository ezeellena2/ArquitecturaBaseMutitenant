using System.Text.Json;
using System.Text.Json.Serialization;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>El esquema JSON de una capacidad, que sale de sus <see cref="CapabilityParameter"/>; lo valida <see cref="CapabilityArguments.IsValid"/>.</summary>
public static class CapabilitySchema
{
    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static JsonElement Of(IReadOnlyList<CapabilityParameter> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return JsonSerializer.SerializeToElement(new
        {
            type = "object",
            additionalProperties = false,
            properties = parameters.ToDictionary(p => p.Name, p => new
            {
                type = p.Type == "integer" ? "integer" : "string",
                format = p.Type == "uuid" ? "uuid" : p.Type == "utc" ? "date-time" : null,
                minimum = p.Type == "integer" ? 1 : (int?)null,
                maximum = p.Name == "pageSize" ? CapabilityLimits.PageRows : p.Type == "integer" ? CapabilityLimits.MaxInteger : (int?)null,
                maxLength = p.Type == "integer" ? (int?)null : MaxLength(p),
                anyOf = p.Name == "pageSize" ? new[] { new { @const = CapabilityLimits.SmallPageRows }, new { @const = CapabilityLimits.PageRows } } : null,
                @enum = p.Values,
            }),
            required = parameters.Where(p => p.Required).Select(p => p.Name).ToArray(),
        }, Options);
    }

    internal static int MaxLength(CapabilityParameter parameter) =>
        parameter.Name == "cursor" ? CapabilityLimits.MaxCursorLength : CapabilityLimits.MaxTextLength;
}
