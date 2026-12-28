using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

/// <summary>Comprueba los datos de una acción MCP antes de resolver su destino y validar la escritura.</summary>
internal sealed record McpActionArguments(AssistantActionDraft Draft, uint? Version, Guid? Key)
{
    internal const string TargetField = "target";
    internal const string VersionField = "version";
    internal const string IdempotencyField = "idempotencyKey";
    internal const string CompanyField = "companyId";

    internal static bool NeedsVersion(AssistantActionDefinition action) =>
        action.Kind is AssistantActionKind.Edit or AssistantActionKind.Remove;

    internal static bool AcceptsVersion(AssistantActionDefinition action) =>
        NeedsVersion(action) || action is { Kind: AssistantActionKind.Other, Target: not null };

    internal static bool NeedsKey(AssistantActionDefinition action) =>
        action.Kind == AssistantActionKind.Create || action.Effect != AssistantActionEffect.None;

    internal static string? CompanyArgumentFor(AssistantActionDefinition action) =>
        action.Requirement.CompanyField ?? action.Fields.SingleOrDefault(field => field is { Name: "company", Type: AssistantActionFieldType.Record })?.Name;

    internal static int ItemsLimit(AssistantActionField field) => field.MaxItems ?? AssistantActionLimits.Candidates;

    private static bool Accepts(AssistantActionField field, JsonElement value) =>
        field.Type != AssistantActionFieldType.Consent && field.Accepts(value)
        && (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() <= ItemsLimit(field));

    internal static Result<McpActionArguments> Parse(AssistantActionDefinition action, JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object) return Invalid(string.Empty);
        var fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        // Los textos se limpian al entrar, como en un pedido HTTP y en una propuesta del Asistente: el largo se mide ya normalizado.
        foreach (var property in arguments.EnumerateObject())
            if (!fields.TryAdd(property.Name, TextNormalizer.CleanJson(property.Value))) return Invalid(property.Name);

        if (!ReadId(fields, TargetField, action.Target is not null, out var target)) return Invalid(TargetField);
        if (!ReadVersion(fields, action, out var version)) return Invalid(VersionField);
        if (!ReadId(fields, IdempotencyField, NeedsKey(action), out var key))
            return NeedsKey(action) ? Error.Validation(ApiErrorCodes.IdempotencyKeyRequired, "An idempotency key is required.") : Invalid(IdempotencyField);
        var companyField = CompanyArgumentFor(action);
        Guid? companyId = null;
        if (fields.Remove(CompanyField, out var company))
        {
            if (companyField is null || !TryId(company, out var exact) || !fields.TryAdd(companyField, company)) return Invalid(CompanyField);
            companyId = exact;
        }
        if (companyField is not null && fields.ContainsKey(companyField) && companyId is null) return Invalid(CompanyField);

        var declared = action.Fields.ToDictionary(field => field.Name, StringComparer.Ordinal);
        foreach (var (name, value) in fields)
        {
            if (declared.TryGetValue(name, out var field) && Accepts(field, value)) continue;
            if (action.DynamicItemsField is { } itemField && itemField.Name == name && Accepts(itemField, value)) continue;
            return Invalid(name);
        }
        if (action.Kind == AssistantActionKind.Create)
        {
            var missing = action.Fields.FirstOrDefault(field => field.Required && !fields.ContainsKey(field.Name));
            if (missing is not null) return Invalid(missing.Name);
        }
        if (action.DynamicItemsField is { Required: true } items && !fields.ContainsKey(items.Name)) return Invalid(items.Name);
        var draft = new AssistantActionDraft(action, null, [.. fields.Select(pair => new AssistantActionInput(pair.Key, pair.Value))])
        {
            TargetId = target,
            CompanyId = companyId,
            RequireExactReferences = true,
        };
        return new McpActionArguments(draft, version, key);
    }

    private static bool ReadId(Dictionary<string, JsonElement> fields, string name, bool required, out Guid? value)
    {
        value = null;
        if (!fields.Remove(name, out var argument)) return !required;
        if (!required || !TryId(argument, out var parsed)) return false;
        value = parsed;
        return true;
    }

    private static bool TryId(JsonElement element, out Guid id)
    {
        id = default;
        return element.ValueKind == JsonValueKind.String && element.TryGetGuid(out id) && id != Guid.Empty;
    }

    private static bool ReadVersion(Dictionary<string, JsonElement> fields, AssistantActionDefinition action, out uint? version)
    {
        version = null;
        var required = NeedsVersion(action);
        if (!fields.Remove(VersionField, out var argument)) return !required;
        if (!AcceptsVersion(action) || argument.ValueKind != JsonValueKind.Number || !argument.TryGetUInt32(out var parsed)) return false;
        version = parsed;
        return true;
    }

    private static ValidationError Invalid(string field) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [ValidationError.ErrorCode] });
}
