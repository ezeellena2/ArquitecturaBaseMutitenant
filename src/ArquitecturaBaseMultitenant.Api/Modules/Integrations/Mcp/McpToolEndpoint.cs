using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using MvcJsonOptions = Microsoft.AspNetCore.Mvc.JsonOptions;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>
/// Lista y ejecuta las herramientas MCP con los permisos vigentes de la credencial. Lo que se rechaza vuelve como resultado, con su código
/// y su texto, para que el otro sistema pueda leerlo: una falla del protocolo le cortaría la conexión.
/// </summary>
internal sealed class McpToolEndpoint(McpCapabilityCatalog catalog, IHttpContextAccessor accessor,
    IOptions<MvcJsonOptions> jsonOptions, McpActionInvoker actions, IntegrationCapabilityCaller caller, McpFeedbackTool feedback,
    McpHelpTool help, ProblemDetailsFactory problems, ITenantAvailability availability, ITenantContext tenant)
{
    private static readonly JsonSerializerOptions ArgumentsJson = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    public async ValueTask<ListToolsResult> ListAsync(CancellationToken ct) =>
        new() { Tools = [.. (await catalog.ListAsync(ct)).Select(entry => entry.Tool)] };

    public async ValueTask<CallToolResult> CallAsync(CallToolRequestParams? request, CancellationToken ct)
    {
        var entry = request?.Name is { Length: > 0 } name ? (await catalog.ListAsync(ct, name)).SingleOrDefault() : null;
        if (entry is null)
            throw new McpProtocolException(McpTexts.Get("ToolNotFound"), McpErrorCode.InvalidParams)
            {
                Data = { ["code"] = "Integrations.Tool.NotFound" },
            };

        // En mantenimiento o sin sus datos no se ejecuta nada (E10-H, K1), y se dice antes de leer los argumentos. Una credencial no tiene una
        // sesión que volver a abrir: alcanza con que la organización haya vuelto.
        if ((await availability.GetAsync(tenant.RequiredTenantId, ct)).Rejection is { } paused) return Error(paused);

        // El tenant viene solamente del principal autenticado. Conservamos todos los demás campos para que los valide el núcleo.
        var arguments = JsonSerializer.SerializeToElement(request?.Arguments?
            .Where(argument => argument.Key != "tenant_id")
            .ToDictionary(argument => argument.Key, argument => argument.Value, StringComparer.Ordinal)
            ?? new Dictionary<string, JsonElement>(StringComparer.Ordinal));
        if (entry.Read is { } read)
        {
            var result = await entry.Invoker!.InvokeAsync(read, arguments, ct);
            return result.IsSuccess ? Success(result.Value) : Error(result.Error);
        }

        if (entry.Action is { } action)
        {
            var result = await actions.InvokeAsync(action.Source, action.Definition, entry.Tool.Name, arguments, caller, ct);
            return result.IsSuccess ? Success(result.Value) : Error(result.Error);
        }

        if (entry.Tool.Name == McpFeedbackTool.Name)
        {
            var result = await feedback.SubmitAsync(arguments, ArgumentsJson, ct);
            return result.IsSuccess ? Success(new { received = true }) : Error(result.Error);
        }

        if (entry.Tool.Name == McpHelpTool.Name)
        {
            var result = await help.SearchAsync(arguments, ArgumentsJson, ct);
            return result.IsSuccess ? Success(result.Value) : Error(result.Error);
        }

        return await ReportAsync(entry, arguments, ct);
    }

    private async Task<CallToolResult> ReportAsync(McpCapability entry, JsonElement arguments, CancellationToken ct)
    {
        var dataset = entry.Report!;
        ReportInput? input;
        try
        {
            input = arguments.Deserialize<ReportInput>(ArgumentsJson);
        }
        catch (JsonException)
        {
            return Error(InvalidReport);
        }
        if (input?.Metrics is null) return Error(InvalidReport);

        var query = new ReportQuery(dataset.Key, dataset.Version, input.Filters ?? [], input.GroupBy ?? [], input.Metrics,
            input.Sort ?? []);
        var result = await entry.Invoker!.InvokeReportAsync(dataset, query, ct);
        if (result.IsFailure) return Error(result.Error);
        return Success(new { result.Value.Columns, Rows = result.Value.RowsForJson(dataset), result.Value.TotalRows, result.Value.Truncated });
    }

    private static readonly Error InvalidReport = Domain.Results.Error.Validation(ReportQueryErrors.InvalidValueCode,
        "The report query is not valid for its dataset.");

    private CallToolResult Success(object? value) => Pack(value, false);

    private CallToolResult Error(Error error)
    {
        // Con el texto del módulo y los errores de cada campo, como en la ruta HTTP: así quien llama sabe qué corregir.
        var details = ProblemDetailsMapper.FromError(error, problems, accessor.HttpContext!);
        if (error.Code == CapabilityErrors.CompanyRequiredCode && error.Metadata?["choices"] is IReadOnlyList<CapabilityCompanyChoice> choices)
            return Pack(new
            {
                Code = CapabilityData.CompanyRequired,
                details.Detail,
                Choices = choices,
                TraceId = details.Extensions[ProblemDetailsMapper.TraceIdExtension]
            }, true);
        details.Extensions.TryGetValue(ProblemDetailsMapper.ErrorsExtension, out var errors);
        return Pack(new ToolError(error.Code, details.Detail, errors, details.Extensions[ProblemDetailsMapper.TraceIdExtension]), true);
    }

    private CallToolResult Pack(object? value, bool failed)
    {
        var structured = JsonSerializer.SerializeToElement(value, jsonOptions.Value.JsonSerializerOptions);
        return new CallToolResult
        {
            IsError = failed,
            StructuredContent = structured,
            Content = [new TextContentBlock { Text = structured.GetRawText() }],
        };
    }

    /// <summary>Un rechazo para quien llama por MCP: el mismo código, texto y campos que da la ruta HTTP.</summary>
    private sealed record ToolError(string Code, string? Detail,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Errors, object? TraceId);

    private sealed record ReportInput(IReadOnlyList<ReportFilter>? Filters, IReadOnlyList<ReportGrouping>? GroupBy,
        IReadOnlyList<ReportMetricSelection>? Metrics, IReadOnlyList<ReportSort>? Sort);
}
