using System.Globalization;
using System.Resources;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant;

/// <summary>Contribuye únicamente a las rutas y esquemas del módulo instalado.</summary>
internal sealed partial class AssistantContractContributor : IHttpContractContributor
{
    private static readonly ResourceManager Resources = new("ArquitecturaBaseMultitenant.Application.Modules.Assistant.Resources.AssistantTexts", typeof(AssistantStateResponse).Assembly);
    private static string Resource(string code, string culture) => Resources.GetString(code, CultureInfo.GetCultureInfo(culture)) ?? code;

    public void Describe(OpenApiDocument document)
    {
        DescribeSchemas(document);
        DescribeProposals(document);
        if (document.Components?.Schemas?.TryGetValue("AssistantAttachmentSummaryResponse", out var attachmentSchema) == true
            && attachmentSchema is OpenApiSchema attachment && attachment.Properties?["mediaType"] is OpenApiSchema mediaType)
            mediaType.Enum = AssistantTechnicalLimits.BusinessAttachmentMediaTypes.Select(value => (JsonNode)JsonValue.Create(value)!).ToList();
        if (document.Components?.Schemas?.TryGetValue("SendAssistantMessageHttpRequest", out var sendSchema) == true
            && sendSchema is OpenApiSchema send && send.Properties is { } properties)
        {
            if (properties.TryGetValue("attachmentIds", out var attachmentIds) && attachmentIds is OpenApiSchema ids)
                ids.MaxItems = AssistantTechnicalLimits.MaxAttachments;
            if (properties.TryGetValue("authoringKind", out var authoringKind) && authoringKind is OpenApiSchema kind)
                kind.Description = "Intención explícita de armar un formulario (Form) o catálogo (Catalog). Sólo en Empresa, "
                    + "con Formularios habilitado y el permiso correspondiente. Se aplica únicamente a este turno, también si lleva audio.";
        }

        foreach (var (path, item) in document.Paths.Where(pair => IsOwnPath(pair.Key)))
            foreach (var (method, operation) in item.Operations ?? [])
            {
                var errors = Errors(path, method);
                if (IsAudio(path) && operation.Responses?.ContainsKey("501") == true)
                    errors.Add(HttpContractDocumentation.CoreError(501, ContractErrors.NotImplementedCode));
                var declaredStatuses = errors.Select(error => System.Text.Json.JsonSerializer.Serialize(error.Status)).ToHashSet(StringComparer.Ordinal);
                foreach (var status in operation.Responses?.Keys.ToArray() ?? [])
                    if (int.TryParse(status, out var code) && code >= 400 && !declaredStatuses.Contains(status)) operation.Responses!.Remove(status);
                var idempotent = IsIdempotent(path, method);
                var mode = path.EndsWith("/messages", StringComparison.Ordinal) ? "DurableStream"
                    : path.EndsWith("/conversations", StringComparison.Ordinal) || path.Contains("/quick/", StringComparison.Ordinal)
                        || path.EndsWith("/attachments", StringComparison.Ordinal) || IsAudio(path) ? "DurableReference" : "BufferedJson";
                HttpContractDocumentation.Describe(document, path, method,
                    "Asistente privado con consultas fijas, turnos durables por SSE, archivos privados y exportación. "
                    + "Identidad, acceso y organización se derivan del contexto firmado. JSON estricto; UTC con Z; versiones uint/xmin. "
                    + Description(path, method), errors, idempotent, authenticated: true,
                    examples: RequestExamples(path, method));
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create(path.StartsWith("/api/me/", StringComparison.Ordinal) ? "consumer"
                    : path.StartsWith("/api/organization/", StringComparison.Ordinal) ? "business" : "platform")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(Permissions(path, method));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create(path.StartsWith("/api/platform/", StringComparison.Ordinal)
                    ? IsChat(path) ? "installed-and-chat-available" : "installed-management" : "feature:assistant")!);
                if (idempotent) operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create(mode)!);
                foreach (var response in operation.Responses?.Values.AsEnumerable() ?? [])
                    if (response.Content?.ContainsKey("application/json") == true)
                    { response.Content.Remove("text/plain"); response.Content.Remove("text/json"); }
                if (operation.Responses?.TryGetValue("200", out var result) == true
                    || operation.Responses?.TryGetValue("201", out result) == true)
                    AddSuccessExample(result, path, method, document);
                if (path.EndsWith("/messages", StringComparison.Ordinal) && method == HttpMethod.Post) DescribeStream(operation, document);
                DescribeUploadsAndAvailability(operation, path, method);
                DescribeFiles(operation, path, method);
                DescribeQuery(operation, path);
                DescribeHeaders(operation, path);
                DescribeAudio(operation, path, method);
                EnrichRateLimitExamples(operation);
            }
    }

    private static void EnrichRateLimitExamples(OpenApiOperation operation)
    {
        if (operation.Responses?.TryGetValue("429", out var limited) != true
            || limited?.Content?.TryGetValue("application/problem+json", out var problem) != true
            || problem is null)
            return;
        foreach (var (key, example) in problem.Examples ?? new Dictionary<string, IOpenApiExample>())
        {
            if (key.StartsWith("Assistant.Limit.DailyReached.", StringComparison.Ordinal) && example.Value is JsonObject body)
            { body["dailyLimit"] = 50; body["dailyResetAtUtc"] = "2026-10-10T00:00:00Z"; }
            else if ((key.StartsWith("Assistant.Limit.MonthlyReached.", StringComparison.Ordinal)
                      || key.StartsWith("Assistant.Limit.PersonalMonthlyReached.", StringComparison.Ordinal))
                     && example.Value is JsonObject monthlyBody)
            {
                monthlyBody["monthlyResetAtUtc"] = "2026-11-01T00:00:00Z";
            }
        }
    }

    private static bool IsOwnPath(string path) => path.StartsWith("/api/me/assistant", StringComparison.Ordinal)
        || path.StartsWith("/api/organization/assistant", StringComparison.Ordinal)
        || path.StartsWith("/api/platform/assistant", StringComparison.Ordinal)
        || path.StartsWith("/api/platform/tenants/", StringComparison.Ordinal) && path.EndsWith("/assistant/policy", StringComparison.Ordinal);

    /// <summary>
    /// Las rutas de la propuesta no crean ni envían: attempts devuelve la misma clave y applied se comprueba (ADR 0068 §10). La
    /// descarga de un reporte tampoco: arma la planilla de nuevo cada vez.
    /// </summary>
    private static bool IsIdempotent(string path, HttpMethod method) => method == HttpMethod.Post && !IsProposal(path) && !IsReport(path);

    private static bool IsProposal(string path) => path.StartsWith("/api/organization/assistant/proposals/", StringComparison.Ordinal);

    private static bool IsReport(string path) => path.StartsWith("/api/organization/assistant/reports/", StringComparison.Ordinal);

    private static bool IsChat(string path) => !path.Contains("/settings", StringComparison.Ordinal)
        && !path.Contains("/usage", StringComparison.Ordinal) && !path.Contains("/models", StringComparison.Ordinal) && !path.Contains("/policy", StringComparison.Ordinal)
        && !path.EndsWith("/catalog", StringComparison.Ordinal) && !IsOperations(path);

    private static JsonArray Permissions(string path, HttpMethod method)
    {
        if (path.StartsWith("/api/me/", StringComparison.Ordinal)) return [];
        if (path.StartsWith("/api/organization/", StringComparison.Ordinal)) return new JsonArray(IsChat(path) ? Domain.Authorization.Permissions.Assistant.Use : Domain.Authorization.Permissions.Assistant.Configure);
        if (path.EndsWith("/policy", StringComparison.Ordinal)) return new JsonArray(method == HttpMethod.Get ? Domain.Authorization.PlatformPermissions.Tenants.Read : Domain.Authorization.PlatformPermissions.Tenants.Manage);
        if (IsChat(path)) return new JsonArray(Domain.Authorization.PlatformPermissions.Assistant.Use);
        return new JsonArray(path.EndsWith("/usage", StringComparison.Ordinal) || path.EndsWith("/catalog", StringComparison.Ordinal)
            ? Domain.Authorization.PlatformPermissions.Assistant.Read : Domain.Authorization.PlatformPermissions.Assistant.Configure);
    }

    private static void DescribeStream(OpenApiOperation operation, OpenApiDocument document)
    {
        operation.Responses!["200"] = new OpenApiResponse
        {
            Description = "Primera admisión: SSE; replay terminal: JSON privado reautorizado.",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["text/event-stream"] = new() { Schema = new OpenApiSchemaReference("AssistantStreamHttpResponse", document) },
                ["application/json"] = new() { Schema = new OpenApiSchemaReference("AssistantTurnResultResponse", document), Examples = new Dictionary<string, IOpenApiExample> { ["terminalReplay"] = new OpenApiExample { Value = Example(document.Components!.Schemas!["AssistantTurnResultResponse"], document, 0) } } },
            },
        };
        var events = new JsonArray();
        foreach (var (eventName, payload) in new[] { ("start", "AssistantStartEventResponse"), ("queue", "AssistantQueueEventResponse"), ("delta", "AssistantDeltaEventResponse"), ("tool", "AssistantToolEventResponse"), ("title", "AssistantTitleEventResponse"), ("done", "AssistantTurnResultResponse"), ("error", "AssistantErrorEventResponse") })
            events.Add(new JsonObject { ["event"] = eventName, ["schema"] = new JsonObject { ["$ref"] = "#/components/schemas/" + payload }, ["example"] = Example(document.Components!.Schemas![payload], document, 0) });
        operation.Extensions!["x-sse-events"] = new JsonNodeExtension(events);
        operation.Extensions["x-sse-wire"] = new JsonNodeExtension(new JsonObject { ["encoding"] = "UTF-8", ["id"] = "<turnId>:<sequence>", ["heartbeatSeconds"] = 15, ["data"] = "payload JSON only; {event,data} is the typed transport/OpenAPI envelope", ["cacheControl"] = "no-store", ["flush"] = "per fragment", ["terminal"] = "done|error" });
    }

    private static void DescribeFiles(OpenApiOperation operation, string path, HttpMethod method)
    {
        if (path.EndsWith("/attachments", StringComparison.Ordinal) && method == HttpMethod.Post)
        {
            var formats = path.StartsWith("/api/organization/", StringComparison.Ordinal)
                ? "PNG/JPEG/WebP/PDF o, para autoría autorizada, DOCX/XLSX/CSV" : "PNG/JPEG/WebP/PDF";
            operation.RequestBody = new OpenApiRequestBody
            {
                Required = true,
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["multipart/form-data"] = new()
                    {
                        Schema = new OpenApiSchema
                        {
                            Type = JsonSchemaType.Object,
                            Required = new HashSet<string>(StringComparer.Ordinal) { "file", "conversationVersion" },
                            Properties = new Dictionary<string, IOpenApiSchema>
                            {
                                ["file"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary", Description = $"Un archivo {formats}, hasta {AssistantTechnicalLimits.MaxAttachmentBytes} bytes." },
                                ["conversationVersion"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "uint32", Minimum = "0", Maximum = "4294967295" },
                            },
                        },
                        Examples = new Dictionary<string, IOpenApiExample> { ["upload"] = new OpenApiExample { Description = "FormData: file contiene un archivo y conversationVersion=1; no JSON/base64.", Value = new JsonObject { ["file"] = "(binary PNG/JPEG/WebP/PDF)", ["conversationVersion"] = 1 } } },
                    },
                },
            };
        }
        if (method != HttpMethod.Get || !path.EndsWith("/export", StringComparison.Ordinal) && !path.Contains("/attachments/", StringComparison.Ordinal)) return;
        if (operation.Responses!["200"] is not OpenApiResponse response) return;
        var mediaTypes = path.EndsWith("/export", StringComparison.Ordinal) ? new[] { "text/markdown", "application/pdf" }
            : path.StartsWith("/api/organization/", StringComparison.Ordinal) ? AssistantTechnicalLimits.BusinessAttachmentMediaTypes
            : AssistantTechnicalLimits.AttachmentMediaTypes;
        response.Content = mediaTypes.ToDictionary(value => value, value => new OpenApiMediaType
        {
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" },
            Examples = new Dictionary<string, IOpenApiExample> { ["download"] = new OpenApiExample { Description = "Bytes privados del formato solicitado; filename autorizado en Content-Disposition.", Value = JsonValue.Create(value == "text/markdown" ? "# Conversación\n\nConsulta y respuesta." : "(binary content)") } },
        });
    }

    private static void DescribeQuery(OpenApiOperation operation, string path)
    {
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.In != ParameterLocation.Query || string.IsNullOrEmpty(parameter.Name)) continue;
            parameter.Name = char.ToLowerInvariant(parameter.Name[0]) + parameter.Name[1..];
            if (parameter.Schema is OpenApiSchemaReference reference)
                parameter.Schema = new OpenApiSchema { AllOf = [reference] };
            if (parameter.Schema is not OpenApiSchema schema) continue;
            switch (parameter.Name)
            {
                case "month":
                    parameter.Required = true;
                    parameter.Example = JsonValue.Create("2026-10");
                    schema.Type = JsonSchemaType.String;
                    schema.Pattern = "^(?!0000)[0-9]{4}-(0[1-9]|1[0-2])$";
                    break;
                case "version":
                    parameter.Required = true;
                    schema.Type = JsonSchemaType.Integer;
                    schema.Format = "uint32";
                    schema.Minimum = "0";
                    schema.Maximum = "4294967295";
                    break;
                case "limit":
                    schema.Minimum = "1"; schema.Maximum = "100";
                    schema.Default = JsonValue.Create(path.EndsWith("/conversations", StringComparison.Ordinal) ? 20 : 50);
                    break;
                case "page": schema.Minimum = "1"; schema.Default = JsonValue.Create(1); break;
                case "pageSize":
                    schema.Minimum = "10"; schema.Maximum = "100";
                    schema.Enum = [JsonValue.Create(10)!, JsonValue.Create(20)!, JsonValue.Create(50)!, JsonValue.Create(100)!];
                    schema.Default = JsonValue.Create(20);
                    break;
                case "format": schema.Default = JsonValue.Create("markdown"); break;
                case "groupBy": schema.Default = JsonValue.Create("day"); break;
                case "search": schema.MaxLength = 100; break;
            }
        }
    }

    private static void DescribeHeaders(OpenApiOperation operation, string path)
    {
        foreach (var (status, response) in operation.Responses ?? [])
        {
            if (response is not OpenApiResponse editable) continue;
            if (status == "201" && !path.EndsWith("/models", StringComparison.Ordinal))
            { editable.Headers ??= new Dictionary<string, IOpenApiHeader>(); editable.Headers["Location"] = new OpenApiHeader { Schema = new OpenApiSchema { Type = JsonSchemaType.String }, Description = "Ruta privada del recurso creado." }; }
            if (status == "503")
            { editable.Headers ??= new Dictionary<string, IOpenApiHeader>(); editable.Headers["Retry-After"] = new OpenApiHeader { Schema = new OpenApiSchema { Type = JsonSchemaType.Integer }, Description = "Opcional: segundos hasta el siguiente intento, iguales a retryAfter, solo cuando la respuesta incluye esa metadata." }; }
            if (status == "200" && (path.Contains("/attachments/", StringComparison.Ordinal) || path.EndsWith("/export", StringComparison.Ordinal) || path.EndsWith("/messages", StringComparison.Ordinal)))
            {
                editable.Headers ??= new Dictionary<string, IOpenApiHeader>(); editable.Headers["Cache-Control"] = new OpenApiHeader { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("no-store")!] } };
                if (!path.EndsWith("/messages", StringComparison.Ordinal)) editable.Headers["Content-Disposition"] = new OpenApiHeader { Schema = new OpenApiSchema { Type = JsonSchemaType.String }, Description = "attachment; filename autorizado y escapado." };
            }
        }
    }
}
