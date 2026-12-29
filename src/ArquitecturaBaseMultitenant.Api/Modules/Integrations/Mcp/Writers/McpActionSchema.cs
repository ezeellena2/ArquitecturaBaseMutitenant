using System.Globalization;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Resources;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

/// <summary>Publica los argumentos admitidos por cada acción MCP y distingue los campos obligatorios de los opcionales.</summary>
internal static class McpActionSchema
{
    internal static JsonElement Of(AssistantActionDefinition action, ResourceManager texts)
    {
        var properties = new JsonObject();
        var required = new List<string>();
        var company = McpActionArguments.CompanyArgumentFor(action);
        foreach (var field in action.Fields)
        {
            var name = field.Name == company ? McpActionArguments.CompanyField : field.Name;
            var shape = field.Name == company ? Id() : Field(field);
            var description = texts.GetString(ActionTexts.FieldKey(action, field.Name), CultureInfo.CurrentUICulture);
            if (description is not null) shape["description"] = description;
            properties[name] = shape;
            if (field.Required && action.Kind == AssistantActionKind.Create) required.Add(name);
        }

        if (action.DynamicItemsField is { } items)
            Add(items.Name, Field(items), items.Required);
        if (action.Target is not null) Add(McpActionArguments.TargetField, Id());
        if (McpActionArguments.AcceptsVersion(action))
            Add(McpActionArguments.VersionField, new JsonObject { ["type"] = "integer", ["minimum"] = 0, ["maximum"] = uint.MaxValue },
                McpActionArguments.NeedsVersion(action));
        if (McpActionArguments.NeedsKey(action)) Add(McpActionArguments.IdempotencyField, Id());
        if (action.Requirement.Kind == AssistantActionRequirementKind.Company && !required.Contains(McpActionArguments.CompanyField, StringComparer.Ordinal))
            Add(McpActionArguments.CompanyField, Id());

        return JsonSerializer.SerializeToElement(McpSchemas.Object(properties, [.. required]));

        void Add(string name, JsonObject shape, bool necessary = true)
        {
            properties[name] = shape;
            if (necessary) required.Add(name);
        }
    }

    private static JsonObject Field(AssistantActionField field) => field.Type switch
    {
        AssistantActionFieldType.WholeNumber => Number(field, "integer"),
        AssistantActionFieldType.DecimalNumber => Number(field, "number"),
        AssistantActionFieldType.Boolean => new JsonObject { ["type"] = "boolean" },
        AssistantActionFieldType.Choices => McpSchemas.Array(new JsonObject
        {
            ["oneOf"] = new JsonArray(McpSchemas.Text(AssistantActionLimits.TextLength), McpSchemas.Object(new JsonObject
            {
                ["op"] = McpSchemas.EnumOf(["add", "remove"]),
                ["value"] = McpSchemas.Text(AssistantActionLimits.TextLength),
            }, "op", "value")),
        }, McpActionArguments.ItemsLimit(field)),
        AssistantActionFieldType.Items => McpSchemas.Array(McpSchemas.Object(new JsonObject
        {
            ["op"] = McpSchemas.EnumOf(["add", "change", "remove"]),
            ["key"] = McpSchemas.Text(AssistantActionLimits.TextLength),
            ["row"] = new JsonObject { ["type"] = "object" },
        }, "op"), McpActionArguments.ItemsLimit(field)),
        _ => McpSchemas.Text(field.MaxLength ?? AssistantActionLimits.TextLength),
    };

    private static JsonObject Number(AssistantActionField field, string type)
    {
        var schema = new JsonObject { ["type"] = type };
        if (field.Minimum is { } minimum) schema["minimum"] = minimum;
        if (field.Maximum is { } maximum) schema["maximum"] = maximum;
        return schema;
    }

    private static JsonObject Id() => new() { ["type"] = "string", ["format"] = "uuid" };
}
