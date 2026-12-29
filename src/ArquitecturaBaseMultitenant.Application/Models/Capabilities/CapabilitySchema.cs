using System.Globalization;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Resources;

namespace ArquitecturaBaseMultitenant.Application.Models.Capabilities;

/// <summary>El esquema JSON de una capacidad, que sale de sus <see cref="CapabilityParameter"/>; lo valida <see cref="CapabilityArguments.IsValid"/>.</summary>
public static class CapabilitySchema
{
    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static JsonElement Of(IReadOnlyList<CapabilityParameter> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return JsonSerializer.SerializeToElement(ObjectSchema(parameters, null, null, CultureInfo.InvariantCulture), Options);
    }

    /// <summary>Esquema de una lectura enriquecido con las descripciones <c>.Param.*</c> de los recursos del área.</summary>
    public static JsonElement ForRead(ReadCapability capability, ResourceManager texts, CultureInfo culture, bool compact = false)
    {
        ArgumentNullException.ThrowIfNull(capability);
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(culture);
        return JsonSerializer.SerializeToElement(ObjectSchema(capability.Parameters, texts, capability, culture, compact), Options);
    }

    private static object ObjectSchema(IReadOnlyList<CapabilityParameter> parameters, ResourceManager? texts,
        ReadCapability? capability, CultureInfo culture, bool compact = false) => new
        {
            type = "object",
            additionalProperties = false,
            properties = parameters.ToDictionary(parameter => parameter.Name,
                parameter => ParameterSchema(parameter,
                    texts is not null && capability is not null
                        ? CapabilityTexts.ReadParameterDescription(texts, capability, parameter.Name, culture) : null, compact, root: true)),
            // La selección de una empresa se resuelve al invocar. La validación interna sigue exigiendo el identificador.
            required = Required(parameters, compact, capability?.Access == Domain.Users.Access.Business),
        };

    private static string[]? Required(IReadOnlyList<CapabilityParameter> fields, bool compact, bool resolveCompany = false)
    {
        var names = fields.Where(field => field.Required && !(resolveCompany && field is { Name: "companyId", Type: "uuid" }))
            .Select(field => field.Name).ToArray();
        return compact && names.Length == 0 ? null : names;
    }

    private static object ParameterSchema(CapabilityParameter parameter, string? description = null, bool compact = false,
        bool root = false) => parameter.Type switch
        {
            // Las dos cotas comunes se indican una vez por turno, solo para los campos de primer nivel sin indicaciones propias.
            "integer" when compact && root && parameter is { Name: "page", IntegerLimit: null, Values: null }
                && description is null => new { type = "integer" },
            "string" when compact && root && parameter is { Name: "search", TextLimit: null, Values: null }
                && description is null => new { type = "string" },
            // El adaptador del proveedor traduce estos límites a texto. Expresarlos una sola vez evita repetirlos
            // en cada lista. El validador de argumentos y el contrato completo de MCP conservan ambos límites.
            "integer" when compact && parameter.Name == "page" && description is null => new
            {
                type = "integer",
                description = FormattableString.Invariant($"1..{MaxInteger(parameter)}"),
            },
            // El esquema viaja en cada consulta. Una enumeración cerrada ya expresa los límites y los dos únicos tamaños.
            "integer" when compact && parameter.Name == "pageSize" => new
            {
                type = "integer",
                description,
                @enum = new[] { CapabilityLimits.SmallPageRows, CapabilityLimits.PageRows },
            },
            "object" => new
            {
                type = "object",
                description,
                additionalProperties = false,
                properties = parameter.Fields!.ToDictionary(field => field.Name, field => ParameterSchema(field, compact: compact)),
                required = Required(parameter.Fields!, compact),
            },
            "array" => new { type = "array", description, items = ParameterSchema(parameter.Item!, compact: compact), maxItems = parameter.MaxItems },
            _ => ScalarSchema(parameter, description, compact),
        };

    private static object ScalarSchema(CapabilityParameter parameter, string? description, bool compact) => new
    {
        type = parameter.Type switch { "integer" => "integer", "boolean" => "boolean", _ => "string" },
        description,
        format = parameter.Type == "uuid" ? "uuid" : parameter.Type == "utc" ? "date-time" : null,
        minimum = parameter.Type == "integer" ? 1 : (int?)null,
        maximum = parameter.Name == "pageSize" ? CapabilityLimits.PageRows : parameter.Type == "integer" ? MaxInteger(parameter) : (int?)null,
        maxLength = parameter.Type is "integer" or "boolean" || compact && HasImplicitLength(parameter)
            ? (int?)null : MaxLength(parameter),
        anyOf = parameter.Name == "pageSize" ? new[] { new { @const = CapabilityLimits.SmallPageRows }, new { @const = CapabilityLimits.PageRows } } : null,
        @enum = parameter.Values,
    };

    private static bool HasImplicitLength(CapabilityParameter parameter) =>
        parameter.Type == "uuid" && MaxLength(parameter) >= 36
        || parameter.Values is { Length: > 0 } values && values.All(value => value.Length <= MaxLength(parameter));

    internal static int MaxInteger(CapabilityParameter parameter) => parameter.IntegerLimit ?? CapabilityLimits.MaxInteger;

    internal static int MaxLength(CapabilityParameter parameter) =>
        parameter.TextLimit ?? (parameter.Name == "cursor" ? CapabilityLimits.MaxCursorLength : CapabilityLimits.MaxTextLength);
}
