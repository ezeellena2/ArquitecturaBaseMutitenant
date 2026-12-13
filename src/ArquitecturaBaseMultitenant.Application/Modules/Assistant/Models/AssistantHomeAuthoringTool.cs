using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

/// <summary>La única herramienta del modelo ordinario que puede pedir un pase de motor. Nunca prepara un borrador.</summary>
public static class AssistantHomeAuthoringTool
{
    public const string Name = "request_home_authoring";
    // El prefijo general de autoría hace que tampoco se confunda con una acción de negocio.
    private const string SealPrefix = "authoring:handoff:";
    private static readonly string[] RequiredProperties = ["intent"];

    internal static IEnumerable<string> Seal(IEnumerable<string> keys) => keys.Select(key => SealPrefix + key);

    internal static IReadOnlySet<string> ReadSealed(IEnumerable<string> offered) => offered
        .Where(key => key.StartsWith(SealPrefix, StringComparison.Ordinal))
        .Select(key => key[SealPrefix.Length..]).Where(AssistantAuthoringTools.Handles).ToHashSet(StringComparer.Ordinal);

    public static AssistantHomeAuthoringKind? ReadKind(JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object || arguments.EnumerateObject().Count() != 1
            || !arguments.TryGetProperty("intent", out var intent) || intent.ValueKind != JsonValueKind.String)
            return null;
        return intent.GetString() switch
        {
            "form" => AssistantHomeAuthoringKind.Form,
            "catalog" => AssistantHomeAuthoringKind.Catalog,
            "continue" => AssistantHomeAuthoringKind.Continue,
            _ => null,
        };
    }

    internal static AIFunctionDeclaration Declare(CultureInfo culture, IReadOnlySet<string> sealedKeys, bool canContinue)
    {
        var intents = new List<string>();
        if (sealedKeys.Contains(AssistantAuthoringTools.ProposeForm)) intents.Add("form");
        if (sealedKeys.Contains(AssistantAuthoringTools.ProposeCatalog)) intents.Add("catalog");
        if (canContinue) intents.Add("continue");
        var schema = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            additionalProperties = false,
            required = RequiredProperties,
            properties = new { intent = new { type = "string", @enum = intents } },
        });
        var description = Resources.AssistantToolTexts.ResourceManager.GetString("Tool." + Name, culture)
            ?? throw new InvalidOperationException("The authoring tool resource is missing.");
        return AIFunctionFactory.CreateDeclaration(Name, description, schema);
    }
}
