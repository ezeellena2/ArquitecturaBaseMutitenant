using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

internal static class McpSchemas
{
    internal static JsonElement Report(ReportDatasetDefinition report)
    {
        var filters = report.Dimensions.Where(dimension => dimension.FilterOperators.Count > 0)
            .Select(dimension => Filter(new JsonObject { ["const"] = dimension.Key }, dimension.FilterOperators)).ToList();
        var dynamicFields = report.DynamicFields;
        if (dynamicFields is not null) filters.Add(Filter(Pattern(dynamicFields.DimensionPattern), Enum.GetValues<ReportFilterOperator>()));
        var grouping = report.Dimensions.Where(dimension => dimension.Groupable).Select(dimension => dimension.Key);
        var metrics = report.Metrics.Select(metric => metric.Key).ToArray();
        var sort = report.Dimensions.Where(dimension => dimension.Sortable).Select(dimension => dimension.Key).Concat(metrics);
        return JsonSerializer.SerializeToElement(Object(new JsonObject
        {
            ["filters"] = Array(new JsonObject { ["oneOf"] = new JsonArray([.. filters]) }, ReportQueryLimits.MaxFilters),
            ["groupBy"] = Array(Object(new JsonObject
            {
                ["dimension"] = Keys(grouping, dynamicFields?.DimensionPattern),
                ["bucket"] = EnumOf(["day", "week", "month"]),
            }, "dimension"), ReportQueryLimits.MaxGroupBy),
            ["metrics"] = Array(Object(new JsonObject { ["key"] = Keys(metrics, dynamicFields?.MetricPattern) }, "key"), ReportQueryLimits.MaxMetrics, 1),
            ["sort"] = Array(Object(new JsonObject
            {
                ["key"] = Keys(sort, dynamicFields?.DimensionPattern, dynamicFields?.MetricPattern),
                ["desc"] = new JsonObject { ["type"] = "boolean" },
            }, "key"), ReportQueryLimits.MaxSort),
        }, "metrics"));
    }

    private static JsonObject Filter(JsonObject dimension, IEnumerable<ReportFilterOperator> operators) => Object(new JsonObject
    {
        ["dimension"] = dimension,
        ["op"] = EnumOf(operators.Select(op => op.ToString().ToLowerInvariant())),
        ["value"] = Text(ReportQueryLimits.MaxValueLength),
        ["values"] = Array(Text(ReportQueryLimits.MaxValueLength), ReportQueryLimits.MaxFilterValues, 1),
        ["from"] = Text(ReportQueryLimits.MaxValueLength),
        ["to"] = Text(ReportQueryLimits.MaxValueLength),
    }, "dimension", "op");

    private static JsonObject Pattern(string pattern) => new()
    {
        ["type"] = "string",
        ["pattern"] = pattern,
        ["maxLength"] = ReportQueryLimits.MaxKeyLength,
    };

    private static JsonObject Keys(IEnumerable<string> fixedKeys, params string?[] patterns)
    {
        var fixedSchema = EnumOf(fixedKeys);
        JsonNode?[] dynamicSchemas = [.. patterns.OfType<string>().Select(Pattern)];
        return dynamicSchemas.Length == 0 ? fixedSchema : new JsonObject { ["anyOf"] = new JsonArray([fixedSchema, .. dynamicSchemas]) };
    }

    internal static JsonObject Object(JsonObject properties, params string[] required) => new()
    {
        ["type"] = "object",
        ["additionalProperties"] = false,
        ["properties"] = properties,
        ["required"] = Strings(required),
    };

    internal static JsonObject Text(int maximum) => new() { ["type"] = "string", ["maxLength"] = maximum };

    internal static JsonObject Array(JsonObject items, int maximum, int minimum = 0) => new()
    {
        ["type"] = "array",
        ["items"] = items,
        ["minItems"] = minimum,
        ["maxItems"] = maximum,
    };

    internal static JsonObject EnumOf(IEnumerable<string> values) => new() { ["type"] = "string", ["enum"] = Strings(values) };

    private static JsonArray Strings(IEnumerable<string> values) => new([.. values.Select(value => (JsonNode?)JsonValue.Create(value))]);
}
