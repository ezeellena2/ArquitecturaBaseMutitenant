using System.Globalization;
using System.Resources;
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
        var companyField = action.CompanyFieldName;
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

    /// <summary>Si hay que decir sobre qué registro. La configuración de la organización es una sola y sale de la credencial.</summary>
    internal static bool NeedsTarget(AssistantActionDefinition action, ResourceManager texts) =>
        action.Target is not null && texts.GetString($"Action.{action.Key}.Target", CultureInfo.InvariantCulture) is null;

    /// <summary>
    /// Lo pedido para revisar: admite nombres y que falten datos. Un dato que no cumple su tipo queda afuera con su motivo; uno que
    /// la acción no tiene es un error de quien llama.
    /// </summary>
    internal static Result<AssistantActionReviewInput> ParseForReview(AssistantActionDefinition action, ResourceManager texts, JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object) return Invalid(string.Empty);
        string? target = null;
        var values = new List<AssistantActionInput>();
        var issues = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var property in arguments.EnumerateObject())
        {
            var value = TextNormalizer.CleanJson(property.Value);
            if (property.Name == TargetField && action.Target is not null)
            {
                if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: <= AssistantActionLimits.TextLength } written)
                    return Invalid(TargetField);
                target = written;
                continue;
            }
            var name = property.Name == CompanyField && action.CompanyFieldName is { } company ? company : property.Name;
            var field = action.Fields.SingleOrDefault(item => item.Name == name)
                ?? (action.DynamicItemsField is { } items && items.Name == name ? items : null);
            if (field is null || values.Exists(item => item.Field == name)) return Invalid(property.Name);
            // Un vacío es un dato que todavía no está.
            if (value.ValueKind == JsonValueKind.Null || (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString()))) continue;
            if (Accepts(field, value)) values.Add(new AssistantActionInput(name, value));
            else issues[name] = ValidationError.ErrorCode;
        }
        if (NeedsTarget(action, texts) && string.IsNullOrWhiteSpace(target)) return Invalid(TargetField);
        return new AssistantActionReviewInput(action, target, Guid.TryParse(target, out var id) && id != Guid.Empty ? id : null, values) { Issues = issues };
    }

    /// <summary>
    /// Lo que corrigió la persona sobre lo revisado. Lo que no tocó queda como estaba, con su motivo si todavía lo tiene. Un vacío
    /// saca el dato.
    /// </summary>
    internal static Result<AssistantActionReviewInput> ParseChanges(AssistantActionDefinition action, AssistantActionReviewInput previous,
        IReadOnlyList<AssistantActionInput> changes)
    {
        var values = previous.Values.ToDictionary(value => value.Field, value => value.Value, StringComparer.Ordinal);
        var issues = previous.Issues.Where(issue => issue.Key.Length > 0).ToDictionary(StringComparer.Ordinal);
        foreach (var change in changes)
        {
            // Las filas se corrigen en la aplicación, y un consentimiento no se propone.
            var field = action.Fields.SingleOrDefault(item => item.Name == change.Field
                && item.Type is not (AssistantActionFieldType.Items or AssistantActionFieldType.Consent));
            if (field is null) return Invalid(change.Field);
            issues.Remove(field.Name);
            values.Remove(field.Name);
            var value = TextNormalizer.CleanJson(change.Value);
            // Al editar, un texto vacío borra lo que había; al crear, no hay nada que mandar.
            var empty = value.ValueKind == JsonValueKind.Null || (value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0)
                || (value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString())
                    && (action.Kind == AssistantActionKind.Create || field.Required));
            if (empty)
            {
                if (field.Required) issues[field.Name] = AssistantActionViewIssues.Required;
            }
            else if (Accepts(field, value)) values[field.Name] = value;
            else issues[field.Name] = ValidationError.ErrorCode;
        }
        return previous with { Values = [.. values.Select(value => new AssistantActionInput(value.Key, value.Value))], Issues = issues };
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
