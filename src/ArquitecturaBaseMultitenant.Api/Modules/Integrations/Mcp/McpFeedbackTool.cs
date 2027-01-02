using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ModelContextProtocol.Protocol;
using DomainResult = ArquitecturaBaseMultitenant.Domain.Results.Result;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>Recibe lo que el agente cuenta sobre una herramienta que su credencial ve ahora, en la dirección por la que entró.</summary>
internal sealed class McpFeedbackTool(IIntegrationFeedbackService feedback, McpCapabilityCatalog catalog, McpViewCatalog views, IHttpContextAccessor accessor)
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
        if (input.Tool is { } tool && !await IsOfferedAsync(tool, ct))
            return Invalid("tool");
        return await feedback.SubmitAsync(input, ct);
    }

    // En la dirección de vistas el agente conoce la acción por su herramienta de revisar.
    private async Task<bool> IsOfferedAsync(string tool, CancellationToken ct) => (await catalog.ListAsync(ct, tool)).Count > 0
        || (McpViewEndpoint.IsCurrent(accessor.HttpContext) && await views.FindReviewAsync(tool, ct) is not null);

    private static ValidationError Invalid(string field) =>
        new(new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [ValidationError.ErrorCode] });
}
