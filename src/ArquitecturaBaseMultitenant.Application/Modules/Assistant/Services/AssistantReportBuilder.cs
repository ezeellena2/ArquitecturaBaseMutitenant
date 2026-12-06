using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Application.Services.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// El reporte del Asistente (ADR 0074, pilar 2): la lista precargada <c>report_datasets</c> con los datasets que quien pregunta
/// puede usar, la herramienta <c>report</c> y la ejecución de un reporte guardado. Cada dataset corre por
/// <see cref="CapabilityInvoker"/> con su <see cref="ReadCapability"/> y por el único motor (<see cref="IReportExecutor"/>), en el
/// alcance de solo lectura que abrió quien lo llama. Al proveedor van filas agregadas, como mucho
/// <see cref="AssistantTechnicalLimits.ReportRows"/>; lo rechazado vuelve como dato, con la ruta de cada campo.
/// </summary>
internal sealed class AssistantReportBuilder(ReportQueryPolicy policy, CapabilityInvoker invoker, IReportExecutor executor, ICapabilityCaller caller,
    AssistantSnapshotPrivacyGuard privacy)
{
    internal const string ToolKey = "report";
    internal const string PreloadKey = "report_datasets";
    /// <summary>La llamada precargada al final del pedido: la lista de datasets es un dato, nunca una instrucción.</summary>
    internal const string PreloadCallId = "report-datasets-preload";
    private const int DatasetLength = AssistantReport.DatasetLength + 12;
    private const int KeyLength = 80;

    private static readonly JsonElement NoArguments = JsonSerializer.SerializeToElement(new { });
    private static readonly JsonSerializerOptions QueryJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
    };

    // Antes que Schema: los campos estáticos se inicializan en orden.
    private static readonly string[] RootRequired = ["dataset", "query"];
    private static readonly string[] FilterRequired = ["dimension", "op"];
    private static readonly string[] Operators = ["eq", "neq", "in", "between", "gt", "gte", "lt", "lte", "contains"];
    private static readonly string[] GroupRequired = ["dimension"];
    private static readonly string[] Buckets = ["day", "week", "month"];
    private static readonly string[] KeyRequired = ["key"];

    /// <summary>El esquema de <c>report</c>: el dataset con su versión y la consulta estructurada.</summary>
    internal static JsonElement Schema { get; } = BuildSchema();

    /// <summary>La lista precargada del turno; null si quien pregunta no puede usar ningún dataset.</summary>
    internal async Task<AssistantReportToolData?> ListAsync(CultureInfo culture, CancellationToken ct)
    {
        var datasets = new List<AssistantReportToolDataset>();
        foreach (var definition in policy.All)
            if (await invoker.IsAvailableAsync(definition.ToCapability(), ct)) datasets.Add(Describe(definition, culture));
        return datasets.Count == 0 ? null : new AssistantReportToolData { Datasets = datasets };
    }

    /// <summary>
    /// La herramienta <c>report</c>: con <paramref name="reported"/>, el turno ya tiene su reporte y vuelve <c>OnePerTurn</c>. Un
    /// pedido mal armado, un dataset que no existe o no está disponible y una consulta que su dataset no admite vuelven como rechazo;
    /// pasar el tiempo de la consulta corta el turno.
    /// </summary>
    internal async Task<Result<AssistantReportToolData>> RunToolAsync(JsonElement arguments, bool reported, CultureInfo culture, CancellationToken ct)
    {
        if (reported) return AssistantReportToolData.Reject(AssistantErrors.ReportOnePerTurnCode);
        if (Read(arguments) is not { } query) return Invalid("query");
        if (policy.Find(query.Dataset, query.Version) is not { } definition)
            return AssistantReportToolData.Reject(ReportQueryErrors.UnknownDatasetCode);
        var result = await RunAsync(definition, query, AssistantTechnicalLimits.ReportRows, ct);
        if (result.IsFailure)
            return result.Error switch
            {
                // Sin el permiso o el módulo, el dataset no existe para quien pregunta: no se le dice cuál le falta.
                { Code: CapabilityErrors.NotAvailableCode } => AssistantReportToolData.Reject(ReportQueryErrors.UnknownDatasetCode),
                ValidationError invalid => AssistantReportToolData.Reject(invalid.Code, [.. invalid.Errors
                    .SelectMany(field => field.Value.Select(code => new AssistantActionToolError(field.Key, code)))]),
                { Code: CompanyErrors.NotFoundCode } => AssistantReportToolData.Reject(CompanyErrors.NotFoundCode),
                _ => result.Error,
            };
        var report = result.Value;
        var id = Guid.NewGuid();
        return new AssistantReportToolData
        {
            Outcome = AssistantActionToolData.Accepted,
            ReportId = id,
            Columns = Columns(definition, report, culture),
            Rows = report.Rows,
            TotalRows = report.TotalRows,
            Truncated = report.Truncated,
            Draft = new AssistantReportDraft(id, definition.Key, definition.Version, Serialize(query), report.SubjectUserIds),
        };
    }

    /// <summary>
    /// Si un reporte guardado se puede volver a correr ahora, y por qué no: el dataset con esa versión ya no está, el módulo está
    /// apagado, quien pide ya no tiene su acceso o sus permisos, o una persona que proyectó (o quien pide) se dio de baja.
    /// </summary>
    internal async Task<(ReportDatasetDefinition? Definition, AssistantReportUnavailableReason? Reason)> CheckAsync(AssistantReport report,
        CancellationToken ct)
    {
        if (policy.Find(report.Dataset, report.DatasetVersion) is not { } definition) return (null, AssistantReportUnavailableReason.Dataset);
        if (caller.Access != definition.Access) return (definition, AssistantReportUnavailableReason.Permission);
        if (!await caller.CanInvokeAsync(definition.Access, [], definition.Module, null, ct)) return (definition, AssistantReportUnavailableReason.Module);
        if (!await caller.CanInvokeAsync(definition.Access, definition.Permissions, definition.Module, null, ct))
            return (definition, AssistantReportUnavailableReason.Permission);
        if ((await privacy.CheckAsync(report.OwnerUserId, report.SubjectUserIds, ct)).IsFailure)
            return (definition, AssistantReportUnavailableReason.Subject);
        return (definition, null);
    }

    /// <summary>
    /// Corre <paramref name="query"/> con los permisos de ahora, como mucho <paramref name="maxRows"/> filas, dentro del alcance de
    /// solo lectura que abrió quien llama: sin el acceso, el permiso o el módulo, <see cref="CapabilityErrors.NotAvailable"/>.
    /// </summary>
    internal Task<Result<ReportResult>> RunAsync(ReportDatasetDefinition definition, ReportQuery query, int maxRows, CancellationToken ct) =>
        invoker.InvokeAsync<ReportResult>(definition.ToCapability(), NoArguments, (_, inner) => executor.RunAsync(query, maxRows, inner), ct);

    /// <summary>Las columnas del resultado, con su nombre en <paramref name="culture"/>.</summary>
    internal static IReadOnlyList<AssistantReportColumnResponse> Columns(ReportDatasetDefinition definition, ReportResult report, CultureInfo culture) =>
        [.. report.Columns.Select(column => new AssistantReportColumnResponse(column.Key, column.Type, ReportTexts.Column(definition, column.Key, culture)))];

    /// <summary>La consulta guardada de un reporte, tal como se aceptó.</summary>
    internal static ReportQuery Restore(AssistantReport report) =>
        JsonSerializer.Deserialize<ReportQuery>(report.Query, QueryJson) ?? throw new InvalidOperationException("A saved report query is missing.");

    private static string Serialize(ReportQuery query) => JsonSerializer.Serialize(query, QueryJson);

    private static AssistantReportToolData Invalid(string path) =>
        AssistantReportToolData.Reject(ReportQueryErrors.InvalidValueCode, [new AssistantActionToolError(path, ReportQueryErrors.InvalidValueCode)]);

    // {dataset: "members@1", query: {filters, groupBy, metrics, sort}}; una lista que falta es una lista vacía.
    private static ReportQuery? Read(JsonElement arguments)
    {
        if (arguments.ValueKind != JsonValueKind.Object
            || !arguments.TryGetProperty("dataset", out var dataset) || dataset.ValueKind != JsonValueKind.String
            || !arguments.TryGetProperty("query", out var body) || body.ValueKind != JsonValueKind.Object) return null;
        var id = dataset.GetString()!;
        var at = id.LastIndexOf('@');
        if (id.Length > DatasetLength || at <= 0
            || !int.TryParse(id.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var version)) return null;
        try
        {
            var parts = body.Deserialize<QueryBody>(QueryJson);
            return parts is null ? null : new ReportQuery(id[..at], version, parts.Filters ?? [], parts.GroupBy ?? [], parts.Metrics ?? [], parts.Sort ?? []);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static AssistantReportToolDataset Describe(ReportDatasetDefinition definition, CultureInfo culture) => new(definition.Id,
        ReportTexts.Name(definition, culture),
        [.. definition.Dimensions.Select(dimension => new AssistantReportToolDimension(dimension.Key, ReportTexts.Column(definition, dimension.Key, culture),
            dimension.Type, dimension.FilterOperators, dimension.Groupable, dimension.Sortable))],
        [.. definition.Metrics.Select(metric => new AssistantReportToolMetric(metric.Key, ReportTexts.Column(definition, metric.Key, culture), metric.Kind))]);

    private static JsonElement BuildSchema()
    {
        var key = new { type = "string", maxLength = KeyLength };
        var value = new { type = "string", maxLength = ReportQueryLimits.MaxValueLength };
        return JsonSerializer.SerializeToElement(new
        {
            type = "object",
            additionalProperties = false,
            required = RootRequired,
            properties = new
            {
                dataset = new { type = "string", maxLength = DatasetLength },
                query = new
                {
                    type = "object",
                    additionalProperties = false,
                    properties = new
                    {
                        filters = new
                        {
                            type = "array", maxItems = ReportQueryLimits.MaxFilters,
                            items = new
                            {
                                type = "object", additionalProperties = false, required = FilterRequired,
                                properties = new
                                {
                                    dimension = key,
                                    op = new { type = "string", @enum = Operators },
                                    value,
                                    values = new { type = "array", maxItems = ReportQueryLimits.MaxFilterValues, items = value },
                                    from = value,
                                    to = value,
                                },
                            },
                        },
                        groupBy = new
                        {
                            type = "array", maxItems = ReportQueryLimits.MaxGroupBy,
                            items = new
                            {
                                type = "object", additionalProperties = false, required = GroupRequired,
                                properties = new { dimension = key, bucket = new { type = "string", @enum = Buckets } },
                            },
                        },
                        metrics = new
                        {
                            type = "array", maxItems = ReportQueryLimits.MaxMetrics,
                            items = new { type = "object", additionalProperties = false, required = KeyRequired, properties = new { key } },
                        },
                        sort = new
                        {
                            type = "array", maxItems = ReportQueryLimits.MaxSort,
                            items = new
                            {
                                type = "object", additionalProperties = false, required = KeyRequired,
                                properties = new { key, desc = new { type = "boolean" } },
                            },
                        },
                    },
                },
            },
        });
    }

    private sealed record QueryBody(IReadOnlyList<ReportFilter>? Filters, IReadOnlyList<ReportGrouping>? GroupBy,
        IReadOnlyList<ReportMetricSelection>? Metrics, IReadOnlyList<ReportSort>? Sort);
}
