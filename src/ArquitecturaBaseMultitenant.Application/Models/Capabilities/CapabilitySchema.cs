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
        return JsonSerializer.SerializeToElement(ObjectSchema(parameters), Options);
    }

    private static object ObjectSchema(IReadOnlyList<CapabilityParameter> parameters) => new
    {
        type = "object",
        additionalProperties = false,
        properties = parameters.ToDictionary(parameter => parameter.Name, ParameterSchema),
        required = parameters.Where(parameter => parameter.Required).Select(parameter => parameter.Name).ToArray(),
    };

    private static object ParameterSchema(CapabilityParameter parameter) => parameter.Type switch
    {
        "object" => ObjectSchema(parameter.Fields!),
        "array" => new { type = "array", items = ParameterSchema(parameter.Item!), maxItems = parameter.MaxItems },
        _ => ScalarSchema(parameter),
    };

    private static object ScalarSchema(CapabilityParameter parameter) => new
    {
        type = parameter.Type switch { "integer" => "integer", "boolean" => "boolean", _ => "string" },
        format = parameter.Type == "uuid" ? "uuid" : parameter.Type == "utc" ? "date-time" : null,
        minimum = parameter.Type == "integer" ? 1 : (int?)null,
        maximum = parameter.Name == "pageSize" ? CapabilityLimits.PageRows : parameter.Type == "integer" ? MaxInteger(parameter) : (int?)null,
        maxLength = parameter.Type is "integer" or "boolean" ? (int?)null : MaxLength(parameter),
        anyOf = parameter.Name == "pageSize" ? new[] { new { @const = CapabilityLimits.SmallPageRows }, new { @const = CapabilityLimits.PageRows } } : null,
        @enum = parameter.Values,
    };

    internal static int MaxInteger(CapabilityParameter parameter) => parameter.IntegerLimit ?? CapabilityLimits.MaxInteger;

    internal static int MaxLength(CapabilityParameter parameter) =>
        parameter.TextLimit ?? (parameter.Name == "cursor" ? CapabilityLimits.MaxCursorLength : CapabilityLimits.MaxTextLength);
}
