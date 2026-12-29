using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ModelContextProtocol.Protocol;
using DomainResult = ArquitecturaBaseMultitenant.Domain.Results.Result;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

internal sealed class McpFeedbackTool(IIntegrationFeedbackService feedback, McpCapabilityCatalog catalog)
{
    internal const string Name = "submit_feedback_v1";

    internal static Tool Describe() => new()
    {
        Name = Name,
        Description = McpTexts.Get("Feedback"),
        Annotations = new ToolAnnotations { ReadOnlyHint = false, DestructiveHint = false },
        InputSchema = JsonSerializer.SerializeToElement(McpSchemas.Object(new JsonObject
        {
            ["kind"] = McpSchemas.EnumOf(["missing", "unexpected", "error", "unclear", "other"]),
            ["detail"] = new JsonObject { ["type"] = "string", ["minLength"] = 1, ["maxLength"] = TextLimits.Description },
            ["tool"] = McpSchemas.Text(IntegrationFeedback.ToolMaxLength),
            ["traceId"] = McpSchemas.Text(IntegrationFeedback.TraceMaxLength),
        }, "kind", "detail")),
    };

    internal async Task<DomainResult> SubmitAsync(JsonElement arguments, JsonSerializerOptions json, CancellationToken ct)
    {
        SubmitIntegrationFeedbackRequest? input;
        try
        {
            input = arguments.Deserialize<SubmitIntegrationFeedbackRequest>(json);
        }
        catch (JsonException)
        {
            return Invalid("kind");
        }

        if (input is null) return Invalid("detail");
        if (input.Tool is { } tool && (await catalog.ListAsync(ct, tool)).Count == 0)
            return Invalid("tool");
        return await feedback.SubmitAsync(input, ct);
    }

    private static ValidationError Invalid(string field) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [ValidationError.ErrorCode] });
}
