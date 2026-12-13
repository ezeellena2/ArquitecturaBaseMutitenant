using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

internal static class FormAuthoringJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    internal static T? Read<T>(JsonElement value) where T : class
    {
        var parsed = Parse<T>(value, "proposal");
        return parsed.IsSuccess ? parsed.Value : null;
    }

    internal static T? Read<T>(string? value) where T : class =>
        value is null ? null : JsonSerializer.Deserialize<T>(value, Options);

    internal static Result<T> Parse<T>(JsonElement value, string argument) where T : class
    {
        if (value.ValueKind != JsonValueKind.Object) return FormProposalErrors.Invalid(argument);
        try
        {
            if (value.Deserialize<T>(Options) is { } parsed) return parsed;
            return FormProposalErrors.Invalid(argument);
        }
        catch (JsonException exception)
        {
            var path = exception.Path;
            return FormProposalErrors.Invalid(path is { Length: > 2 } ? path[2..] : argument);
        }
    }

    internal static JsonElement Write<T>(T value) => JsonSerializer.SerializeToElement(value, Options);
}
