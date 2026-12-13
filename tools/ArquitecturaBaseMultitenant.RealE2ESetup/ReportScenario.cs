using System.Runtime.CompilerServices;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.RealE2ESetup;

/// <summary>
/// Los escenarios de reportes del modelo falso en el entorno aislado (verificación de la etapa catalogo-y-reportes, KAN-335):
/// envuelve la fábrica del modelo falso del recorrido y, sin tocarlo, contesta dos marcadores de lo que escribió la persona.
/// <c>[E2E:report] {"dataset": "whatsapp_chats@1", "query": {…}}</c> llama una vez a <c>report</c> con eso y, con su resultado,
/// contesta <see cref="Reported"/> o <see cref="NotReported"/>; <c>[E2E:datasets]</c> contesta la lista precargada
/// <c>report_datasets</c> que recibió el turno (<see cref="DatasetsPrefix"/> y las claves con su versión, o <see cref="NoDatasets"/>).
/// Sin marcador, contesta el modelo falso de siempre.
/// </summary>
internal static class ReportScenario
{
    internal const string ReportMarker = "[E2E:report]";
    internal const string DatasetsMarker = "[E2E:datasets]";
    internal const string Reported = "Armé el reporte.";
    internal const string NotReported = "No pude armar el reporte con esos datos.";
    internal const string DatasetsPrefix = "Datos que puedo consultar: ";
    internal const string NoDatasets = "No puedo consultar ningún dato para un reporte.";
    private const string ToolKey = "report";
    private const string PreloadCallId = "report-datasets-preload";
    private const string ReportCallId = "e2e-report";
    private const string CatalogPrompt = "Armá un catálogo de repuestos desde este Excel del recorrido.";
    private const string CatalogCallId = "e2e-catalog-spreadsheet";
    private const string CatalogTool = "propose_catalog";

    /// <summary>Reemplaza la fábrica que dejó <c>RecorridoAssistantModule</c> por una que envuelve a su modelo falso.</summary>
    public static void Configure(IServiceCollection services)
    {
        var registered = services.LastOrDefault(row => row.ServiceType == typeof(IChatClientFactory));
        var fake = registered?.ImplementationType
            ?? throw new InvalidOperationException("The isolated fake chat factory must be registered first.");
        services.Remove(registered);
        services.AddScoped(fake);
        services.AddScoped<IChatClientFactory>(provider => new Factory((IChatClientFactory)provider.GetRequiredService(fake)));
    }

    /// <summary>La consulta escrita después de <see cref="ReportMarker"/>: el dataset con su versión y la consulta; sin marcador, null.</summary>
    internal static Dictionary<string, object?>? ReportArguments(string text)
    {
        var start = text.IndexOf(ReportMarker, StringComparison.Ordinal);
        if (start < 0) return null;
        using var document = JsonDocument.Parse(text[(start + ReportMarker.Length)..]);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("dataset", out var dataset) || dataset.ValueKind != JsonValueKind.String
            || !root.TryGetProperty("query", out var query) || query.ValueKind != JsonValueKind.Object
            || root.EnumerateObject().Any(property => property.Name is not ("dataset" or "query")))
            throw new InvalidOperationException("The scripted report scenario needs its dataset and its query.");
        return new Dictionary<string, object?> { ["dataset"] = dataset.GetString(), ["query"] = query.Clone() };
    }

    /// <summary>Las claves con su versión de la lista precargada, en su orden; vacía si el turno no la recibió.</summary>
    internal static IReadOnlyList<string> PreloadedDatasets(object? result)
    {
        if (Json(result) is not { } json) return [];
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object || Property(document.RootElement, "datasets") is not { ValueKind: JsonValueKind.Array } list)
            return [];
        return [.. list.EnumerateArray().Select(row => row.ValueKind == JsonValueKind.Object ? Property(row, "dataset")?.GetString() : null)
            .OfType<string>()];
    }

    /// <summary>Si el resultado de <c>report</c> dice <c>accepted</c>.</summary>
    internal static bool IsAccepted(object? result)
    {
        if (Json(result) is not { } json) return false;
        using var document = JsonDocument.Parse(json);
        return document.RootElement.ValueKind == JsonValueKind.Object
            && Property(document.RootElement, "outcome") is { ValueKind: JsonValueKind.String } outcome && outcome.GetString() == "accepted";
    }

    // Dentro del turno llega el texto que guarda la herramienta; si el turno se rehízo, su forma serializada.
    private static string? Json(object? result) => result switch
    {
        null => null,
        string text => text,
        JsonElement element => element.GetRawText(),
        _ => JsonSerializer.Serialize(result, result.GetType()),
    };

    private static JsonElement? Property(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)) return property.Value;
        return null;
    }

    private sealed class Factory(IChatClientFactory inner) : IChatClientFactory
    {
        public async Task<Result<IChatClient>> CreateAsync(CancellationToken cancellationToken)
        {
            var created = await inner.CreateAsync(cancellationToken);
            return created.IsFailure ? created : Result.Success<IChatClient>(new Client(created.Value));
        }

        public Task<Result> ValidateKeyAsync(string key, Guid modelId, CancellationToken cancellationToken) =>
            inner.ValidateKeyAsync(key, modelId, cancellationToken);
    }

    private sealed class Client(IChatClient inner) : DelegatingChatClient(inner)
    {
        public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages,
            ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var input = messages.ToArray();
            // La hora del pedido va en otro texto del mismo mensaje (0064 §9): el escenario se lee solo de lo que escribió la persona.
            var written = input.LastOrDefault(row => row.Role == ChatRole.User)?.Contents.OfType<TextContent>().FirstOrDefault()?.Text ?? string.Empty;
            var results = input.SelectMany(row => row.Contents).OfType<FunctionResultContent>().ToArray();
            string? reply = null;
            if (ReportArguments(written) is { } arguments)
            {
                var answered = results.FirstOrDefault(row => row.CallId == ReportCallId);
                if (answered is null && options?.Tools?.Any(tool => tool.Name == ToolKey) == true)
                {
                    yield return new ChatResponseUpdate { Role = ChatRole.Assistant, Contents = [new FunctionCallContent(ReportCallId, ToolKey, arguments)] };
                    yield return Usage(ChatFinishReason.ToolCalls);
                    yield break;
                }
                reply = answered is not null && IsAccepted(answered.Result) ? Reported : NotReported;
            }
            else if (written == CatalogPrompt)
            {
                var answered = results.FirstOrDefault(row => row.CallId == CatalogCallId);
                if (answered is null)
                {
                    if (options?.Tools?.Any(tool => tool.Name == CatalogTool) != true)
                        throw new InvalidOperationException("The Testing turn must offer spreadsheet catalog authoring.");
                    var catalog = new Dictionary<string, object?>
                    {
                        ["name"] = "Repuestos del recorrido E25",
                        ["source"] = "manual",
                        ["valueType"] = "text",
                        ["columns"] = new Dictionary<string, int> { ["code"] = 1, ["text"] = 2 },
                        ["hasHeaderRow"] = true,
                    };
                    yield return new ChatResponseUpdate
                    {
                        Role = ChatRole.Assistant,
                        Contents = [new FunctionCallContent(CatalogCallId, CatalogTool, catalog)],
                    };
                    yield return Usage(ChatFinishReason.ToolCalls);
                    yield break;
                }
                reply = IsAccepted(answered.Result) ? "Preparé el catálogo a partir de la planilla." : "La planilla no pudo proponerse.";
            }
            else if (written.Contains(DatasetsMarker, StringComparison.Ordinal))
            {
                var datasets = PreloadedDatasets(results.LastOrDefault(row => row.CallId == PreloadCallId)?.Result);
                reply = datasets.Count == 0 ? NoDatasets : DatasetsPrefix + string.Join(", ", datasets);
            }
            if (reply is null)
            {
                await foreach (var update in base.GetStreamingResponseAsync(input, options, cancellationToken)) yield return update;
                yield break;
            }
            yield return new ChatResponseUpdate(ChatRole.Assistant, reply);
            yield return Usage(ChatFinishReason.Stop);
        }

        private static ChatResponseUpdate Usage(ChatFinishReason reason) => new()
        {
            Contents = [new UsageContent(new UsageDetails { InputTokenCount = 1, OutputTokenCount = 1, TotalTokenCount = 2 })],
            FinishReason = reason,
        };
    }
}
