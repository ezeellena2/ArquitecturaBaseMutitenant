using System.Globalization;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.OpenApi;
using Contract = ArquitecturaBaseMultitenant.Api.OpenApi.HttpContractDocumentation;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>Publica el acceso, los límites y los ejemplos de Soporte sin acoplar el exportador al módulo.</summary>
internal sealed partial class HelpdeskContractContributor : IHttpContractContributor
{
    private const string Organization = "/api/organization/helpdesk";
    private const string Platform = "/api/platform/helpdesk";
    private const string Requests = "/requests";
    private const string Incidents = "/incidents";
    private const string IncidentDetail = Incidents + "/{id}";
    private const string Similar = Organization + Requests + "/similar/search";
    private const string Detail = Requests + "/{id}";
    private const string Intervention = Platform + Detail + "/intervention";
    private const string Capture = Detail + "/captures/{fileId}";
    private const string Settings = Platform + "/settings";
    private const string NoticePreferences = Organization + "/notice-preferences";
    private const string Mute = Organization + Detail + "/mute";
    private const string SortHelp = "sort admite createdAt, title, type, status y number, con un guion adelante para invertirlo. Al cambiarlo se empieza sin after.";
    private const int MaxCaptures = ArquitecturaBaseMultitenant.Domain.Helpdesk.HelpdeskSettingsLimits.MaxCaptures;

    private static void DescribeBudgets(OpenApiDocument document)
    {
        var schemas = document.Components?.Schemas;
        if (schemas is null
            || !schemas.TryGetValue(nameof(UpdateHelpdeskSettingsHttpRequest), out var request)
            || request.Properties is not { } fields
            || !schemas.TryGetValue(nameof(HelpdeskSettingsResponse), out var response)
            || response.Properties is not { } model)
            return;

        foreach (var name in new[] { "dailyClassificationBudget", "monthlyClassificationBudget" })
            fields[name] = model[name];
    }

    public void Describe(OpenApiDocument document)
    {
        LimitCollection(document, nameof(HelpdeskLimitsResponse), "captureTypes", 2);
        LimitCollection(document, nameof(PlatformHelpdeskRequestsResponse), "items", CursorRequest.MaxLimit);
        LimitCollection(document, nameof(HelpdeskRequestPageResponse), "items", CursorRequest.MaxLimit);
        LimitCollection(document, nameof(HelpdeskRequestDetailResponse), "captures", MaxCaptures + 1);
        LimitCollection(document, nameof(PlatformHelpdeskRequestDetailResponse), "captures", MaxCaptures + 1);

        Api(document, Organization + "/limits", HttpMethod.Get, [Permissions.Helpdesk.Request],
            "Informa los topes de capturas. Si video está disponible se admite además un solo video.", HelpdeskContractExamples.Limits);
        Api(document, Organization + "/own-requests", HttpMethod.Get, [Permissions.Helpdesk.Request],
            "Lista los pedidos propios del período de membresía actual. Open incluye recibidos y en curso. " + SortHelp,
            HelpdeskContractExamples.OwnPage);
        Api(document, Organization + Requests, HttpMethod.Get, [Permissions.Helpdesk.ReadAll],
            "Incluye pedidos privados y cerrados de la organización. Se puede filtrar por solicitante. " + SortHelp,
            HelpdeskContractExamples.AllPage);
        Api(document, Organization + Requests, HttpMethod.Post, [Permissions.Helpdesk.Request],
            "Registra el pedido aunque Jira no esté disponible. Repetir la clave solo devuelve el pedido si sigue siendo accesible.",
            HelpdeskContractExamples.Created);
        Api(document, Organization + Detail, HttpMethod.Get, [Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll],
            "Alcanza uno de los permisos. Sin lectura general se ven los propios y seguidos del período actual y los compartidos abiertos.",
            HelpdeskContractExamples.Detail);
        Api(document, Organization + Capture, HttpMethod.Get, [Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll],
            "Alcanza uno de los permisos. Revalida el acceso al pedido y devuelve una sola captura." + PlaybackRead, null);

        Api(document, Platform + Requests, HttpMethod.Get, [PlatformPermissions.Helpdesk.Read],
            "Busca en toda la bandeja. Continúa con after y limit. Cada total indica si supera los mil resultados.",
            HelpdeskContractExamples.Inbox);
        Api(document, Platform + Detail, HttpMethod.Get, [PlatformPermissions.Helpdesk.Read],
            "Registra la consulta antes de entrar a la organización a leer el pedido.", HelpdeskContractExamples.PlatformDetail);
        Api(document, Platform + Capture, HttpMethod.Get, [PlatformPermissions.Helpdesk.Read],
            "Registra cada consulta de una captura antes de acceder a la organización." + PlaybackRead, null);
        DescribeBudgets(document);
        Api(document, Settings, HttpMethod.Get, [PlatformPermissions.Settings.Manage],
            "Devuelve los topes y la versión que se debe enviar al modificarlos.", HelpdeskContractExamples.Settings);
        Api(document, Settings, HttpMethod.Put, [PlatformPermissions.Settings.Manage],
            "Actualiza los topes con motivo y versión. La conservación sin cambios debe cubrir al menos el plazo tras el cierre.",
            HelpdeskContractExamples.UpdatedSettings);
        DescribeIntervention(document);
        DescribeVideo(document);
        DescribeConversation(document);
        DescribeNotices(document);
        DescribeIncidents(document);
        DescribeWebhook(document);
    }

    private static void DescribeIntervention(OpenApiDocument document)
    {
        LimitCollection(document, nameof(HelpdeskInterventionResponse), "candidates", IHelpdeskTicketClient.PageSize);
        RequireField(document, nameof(HelpdeskInterventionHttpRequest), "action", JsonSchemaType.String, 1);
        RequireField(document, nameof(HelpdeskInterventionHttpRequest), "reason", JsonSchemaType.String, 1);
        RequireField(document, nameof(HelpdeskInterventionHttpRequest), "version", JsonSchemaType.Integer);
        Api(document, Intervention, HttpMethod.Get, [PlatformPermissions.Helpdesk.Manage],
            "Devuelve Link con las coincidencias verificadas sin preselección o Resume sin opciones.",
            HelpdeskContractExamples.Intervention);
        Api(document, Intervention, HttpMethod.Put, [PlatformPermissions.Helpdesk.Manage],
            "Requiere segundo factor reciente, motivo y versión. Enviar key solo para Link. Tras confirmar, releer la ficha.", null);
    }

    private static void DescribeIncidents(OpenApiDocument document)
    {
        LimitCollection(document, nameof(PlatformHelpdeskIncidentsResponse), "items", CursorRequest.MaxLimit);
        Api(document, Organization + IncidentDetail, HttpMethod.Get, [Permissions.Helpdesk.ReadAll],
            "Permite ver la referencia, la fecha y el estado del pedido de Sistema de la organización.",
            HelpdeskContractExamples.IncidentSummary);
        Api(document, Platform + Incidents, HttpMethod.Get, [PlatformPermissions.Helpdesk.Read],
            "Lista los incidentes globales y de organizaciones, del más reciente al más antiguo. Continuá con after y limit.",
            HelpdeskContractExamples.Incidents);
        Api(document, Platform + IncidentDetail, HttpMethod.Get, [PlatformPermissions.Helpdesk.Read],
            "Muestra el incidente, las repeticiones y el diagnóstico técnico sin el mensaje de la excepción.",
            HelpdeskContractExamples.IncidentDetail);
    }

    private static void DescribeNotices(OpenApiDocument document)
    {
        const string update = nameof(UpdateHelpdeskNoticePreferencesHttpRequest);
        RequireField(document, update, "reply", JsonSchemaType.Boolean);
        RequireField(document, update, "resolution", JsonSchemaType.Boolean);
        RequireField(document, update, "reopening", JsonSchemaType.Boolean);
        RequireField(document, update, "version", JsonSchemaType.Integer);
        RequireField(document, nameof(MuteHelpdeskHttpRequest), "untilUtc", JsonSchemaType.String | JsonSchemaType.Null);
        RequireField(document, nameof(MuteHelpdeskHttpRequest), "version", JsonSchemaType.Integer);
        Api(document, NoticePreferences, HttpMethod.Get, [Permissions.Helpdesk.Request],
            "Consulta las preferencias propias del período actual. Con requestId incluye el silencio y su muteVersion solo para un participante.",
            HelpdeskContractExamples.NoticePreferences);
        Api(document, NoticePreferences, HttpMethod.Put, [Permissions.Helpdesk.Request],
            "Guarda los tres motivos de aviso con la versión de las preferencias y devuelve la versión nueva.",
            HelpdeskContractExamples.UpdatedNoticePreferences);
        Api(document, Mute, HttpMethod.Put, [Permissions.Helpdesk.Request],
            "Usa muteVersion como version. Indicá hasta cuándo silenciar en UTC o enviá null para dejar de silenciar. Volvé a consultar con requestId antes de cambiarlo.", null);
    }

    private static void DescribeConversation(OpenApiDocument document)
    {
        // Los DTO admiten null para que el validador responda con el error localizado del campo.
        RequireField(document, nameof(HelpdeskSimilarHttpRequest), "title", JsonSchemaType.String,
            HelpdeskSimilarRequest.MinimumTitleLength);
        RequireField(document, nameof(HelpdeskJoinHttpRequest), "version", JsonSchemaType.Integer);
        LimitCollection(document, nameof(HelpdeskSimilarResponse), "items", HelpdeskSimilarResponse.MaxItems);
        LimitCollection(document, nameof(HelpdeskMessagePageResponse), "items", CursorRequest.MaxLimit);
        string[] either = [Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll];
        const string path = Organization + Detail;
        Api(document, Similar, HttpMethod.Post, [Permissions.Helpdesk.Request],
            "Busca por título hasta tres pedidos abiertos compartidos. No guarda el borrador.", HelpdeskContractExamples.Similar);
        Api(document, path + "/joins", HttpMethod.Post, [Permissions.Helpdesk.Request],
            "Suma a la persona al pedido compartido abierto en la versión que vio. Registra una sola respuesta.", HelpdeskContractExamples.Reply);
        Api(document, path + "/messages", HttpMethod.Get, either,
            "Lista la conversación visible sin marcarla como leída.", HelpdeskContractExamples.Messages);
        Api(document, path + "/seen", HttpMethod.Put, [Permissions.Helpdesk.Request],
            "Confirma hasta el último mensaje que se mostró sin huecos en el período actual.", null);
        Api(document, path + "/replies", HttpMethod.Post, either,
            "Recibe una respuesta del participante o del responsable con lectura general si falta el autor.", HelpdeskContractExamples.Reply);
        Api(document, path + "/confirmation", HttpMethod.Post, [Permissions.Helpdesk.Request],
            "El autor confirma una resolución vigente. Para reabrirla explica qué sigue pasando.", null);
        Api(document, path + "/refresh", HttpMethod.Post, either,
            "Solicita una lectura del pedido vinculado sin volver a crearlo.", null);
        Api(document, path, HttpMethod.Delete, either,
            "El autor o quien tiene helpdesk.delete puede retirar un pedido cerrado sin entregas pendientes. Conserva el caso externo.", null);
    }

    private static void Api(OpenApiDocument document, string path, HttpMethod method, string[] permissions,
        string description, object? example)
    {
        if (Contract.Find(document, path, method) is not { } operation) return;
        var platform = path.StartsWith(Platform, StringComparison.Ordinal);
        var create = RequiresKey(path, method);
        Contract.Describe(document, path, method, description, Errors(path, method), idempotent: create, authenticated: true,
            examples: method == HttpMethod.Put && path == Settings ? HelpdeskContractExamples.Update
                : path == Intervention && method == HttpMethod.Put ? HelpdeskContractExamples.InterventionBody
                : HelpdeskContractExamples.ConversationBody(path));
        Contract.CamelCaseQueryParameters(operation);

        var extensions = operation.Extensions!;
        extensions["x-access"] = new JsonNodeExtension(JsonValue.Create(platform ? "platform" : "business")!);
        extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create(platform ? "installed-management" : "feature:" + HelpdeskFeature.Key)!);
        extensions["x-permissions"] = new JsonNodeExtension(new JsonArray([.. permissions.Select(value => JsonValue.Create(value))]));
        if (create && !path.EndsWith("/refresh", StringComparison.Ordinal))
        {
            extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create(nameof(IdempotencyMode.DurableReference))!);
            if (path == Organization + Requests) DescribeUpload(operation);
        }

        if (example is null)
        {
            if (path.EndsWith(Capture, StringComparison.Ordinal)) DescribeCapture(operation);
            return;
        }
        var status = create && path != Videos ? "202" : "200";
        Contract.AddJsonResponseExample(operation, status, "s1", HelpdeskContractExamples.Json(example));
        if (operation.Responses?.TryGetValue(status, out var value) == true && value is OpenApiResponse response)
        {
            response.Headers ??= new Dictionary<string, IOpenApiHeader>();
            response.Headers["Cache-Control"] = new OpenApiHeader
            {
                Description = "No almacenar información privada de Soporte.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("no-store")!] },
            };
        }
    }

    private static bool CanReturnRequestNotFound(string path, HttpMethod method) =>
        path == NoticePreferences || path.StartsWith(Organization + Detail, StringComparison.Ordinal)
        || path.EndsWith(IncidentDetail, StringComparison.Ordinal)
        || path.EndsWith(Detail, StringComparison.Ordinal) || path.EndsWith(Capture, StringComparison.Ordinal)
        || path == Block || method == HttpMethod.Post;

    private static List<HttpContractError> Errors(string path, HttpMethod method)
    {
        List<HttpContractError> errors =
        [
            Contract.CoreError(401, ApiErrorCodes.Unauthorized),
            Contract.CoreError(403, ApiErrorCodes.Forbidden),
            Contract.CoreError(404, ApiErrorCodes.NotFound),
            Contract.CoreError(500, ApiErrorCodes.Unexpected),
        ];
        if (path.StartsWith(Organization, StringComparison.Ordinal))
            errors.Add(Contract.CoreError(403, "Legal.AcceptanceRequired"));
        if (CanReturnRequestNotFound(path, method))
            errors.Add(ModuleError(404, HelpdeskRequestErrors.NotFoundCode));
        if (path != Organization + "/limits" && (path != Settings || method == HttpMethod.Put))
        {
            errors.Add(Contract.CoreError(400, ApiErrorCodes.InvalidRequest));
            errors.Add(Contract.CoreError(400, ValidationError.ErrorCode));
        }
        if (path == Intervention)
        {
            errors.Add(ModuleError(404, HelpdeskRequestErrors.NotFoundCode));
            errors.Add(Contract.CoreError(409, ApiErrorCodes.ConcurrencyConflict));
            errors.Add(Contract.CoreError(503, ApiErrorCodes.ServiceUnavailable));
        }
        else if (path == Settings && method == HttpMethod.Get)
            errors.Add(Contract.CoreError(409, ApiErrorCodes.ConcurrencyConflict));
        else if (method == HttpMethod.Put && (path is Settings or NoticePreferences or Mute) || method == HttpMethod.Delete)
            errors.Add(Contract.CoreError(409, ApiErrorCodes.ConcurrencyConflict, "version"));
        else if (path.EndsWith("/seen", StringComparison.Ordinal))
            errors.Add(ModuleError(409, HelpdeskRequestErrors.SeenAheadCode));
        else if (path.StartsWith(Organization + Detail + "/", StringComparison.Ordinal)
            && !path.EndsWith(Capture, StringComparison.Ordinal) && !path.EndsWith(Playback, StringComparison.Ordinal))
            errors.Add(Contract.CoreError(409, ApiErrorCodes.ConcurrencyConflict));
        if (RequiresKey(path, method))
            errors.AddRange([
                Contract.CoreError(400, ApiErrorCodes.IdempotencyKeyRequired),
                Contract.CoreError(409, ApiErrorCodes.InProgress),
                Contract.CoreError(422, ApiErrorCodes.IdempotencyKeyReused),
            ]);
        if (method == HttpMethod.Post && path == Organization + Requests)
            errors.AddRange([
                ModuleError(400, HelpdeskRequestErrors.TooManyFilesCode, "files[]"),
                ModuleError(400, HelpdeskRequestErrors.DuplicateFileCode, "files[]"),
                ModuleError(400, HelpdeskRequestErrors.FileTypeNotAllowedCode, "files[]"),
                ModuleError(409, HelpdeskRequestErrors.FilesUnavailableCode),
                ModuleError(413, HelpdeskRequestErrors.FileTooLargeCode),
                ModuleError(429, HelpdeskRequestErrors.HourlyLimitReachedCode),
                ModuleError(429, HelpdeskRequestErrors.UploadBusyCode),
                ModuleError(429, HelpdeskRequestErrors.UploadQueueFullCode),
            ]);
        return errors;
    }

    private static void DescribeCapture(OpenApiOperation operation)
    {
        HttpFileContractDocumentation.Describe(operation, thumbnail: true, ranges: true);
        if (operation.Responses?.TryGetValue("200", out var response) == true && response is OpenApiResponse { Content: { } images })
        {
            images["image/png"] = Binary();
            images["video/mp4"] = Binary();
        }
        if (operation.Responses?.TryGetValue("206", out var partial) == true && partial is OpenApiResponse video)
            video.Content = new Dictionary<string, OpenApiMediaType> { ["video/mp4"] = Binary() };
    }

    private static void DescribeUpload(OpenApiOperation operation)
    {
        var body = new OpenApiSchema
        {
            Type = JsonSchemaType.Object,
            Required = new HashSet<string>(StringComparer.Ordinal) { "type", "title", "description", "visibility" },
            Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
            {
                ["type"] = EnumSchema<HelpdeskRequestType>(),
                ["title"] = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = HelpdeskRequest.TitleMaxLength },
                ["description"] = new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = TextLimits.LongText },
                ["visibility"] = EnumSchema<HelpdeskVisibility>(),
                ["screen"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["screenPath"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["lastTraceId"] = new OpenApiSchema { Type = JsonSchemaType.String },
                ["videoGrantId"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.String,
                    Format = "uuid",
                    Description = "Reserva del video ya completada en el período de membresía actual."
                },
                ["files[]"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array,
                    MaxItems = MaxCaptures,
                    Description = "Una parte files[] por PNG o JPEG. Consultar los límites vigentes antes de adjuntar.",
                    Items = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" },
                },
            },
        };
        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["multipart/form-data"] = new() { Schema = body, Examples = HelpdeskContractExamples.Create },
            },
        };
    }

    private static void DescribeWebhook(OpenApiDocument document)
    {
        const string path = "/webhooks/helpdesk/jira";
        if (Contract.Find(document, path, HttpMethod.Post) is not { } operation) return;
        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new() { Schema = new OpenApiSchema { Type = JsonSchemaType.Object } },
            },
        };
        Contract.Describe(document, path, HttpMethod.Post,
            "Valida X-Hub-Signature (sha256=hex) sobre los bytes originales (máximo 5 MiB). Comprueba sitio, proyecto, vínculo y etiquetas de instalación, organización y pedido. Devuelve 204 al guardar la señal o descartar una ajena o repetida. Sin secreto configurado devuelve 404.",
            [
                ModuleError(401, HelpdeskRequestErrors.InvalidSignatureCode),
                Contract.CoreError(404, ApiErrorCodes.NotFound),
                ModuleError(413, HelpdeskRequestErrors.WebhookPayloadTooLargeCode),
                Contract.CoreError(429, RateLimitErrors.ExceededCode),
                Contract.CoreError(500, ApiErrorCodes.Unexpected),
                Contract.CoreError(503, ApiErrorCodes.ServiceUnavailable),
            ], examples: HelpdeskContractExamples.Jira);
        if (operation.Parameters?.OfType<OpenApiParameter>().FirstOrDefault(parameter =>
            parameter.In == ParameterLocation.Header && parameter.Name == "X-Hub-Signature") is { } signature)
            signature.Required = true;
    }

    private static OpenApiSchema EnumSchema<T>() where T : struct, Enum => new()
    {
        Type = JsonSchemaType.String,
        Enum = [.. Enum.GetNames<T>().Select(name => (JsonNode)JsonValue.Create(name)!)],
    };

    private static void RequireField(OpenApiDocument document, string schema, string property, JsonSchemaType type,
        int? minLength = null)
    {
        if (document.Components?.Schemas?.TryGetValue(schema, out var value) != true || value is not OpenApiSchema request
            || request.Properties?.TryGetValue(property, out var member) != true || member is not OpenApiSchema field) return;
        request.Required ??= new HashSet<string>(StringComparer.Ordinal);
        request.Required.Add(property);
        field.Type = type;
        if (minLength.HasValue) field.MinLength = minLength.Value;
    }

    private static void LimitCollection(OpenApiDocument document, string schema, string property, int maximum)
    {
        if (document.Components?.Schemas?.TryGetValue(schema, out var value) == true && value is OpenApiSchema response
            && response.Properties?.TryGetValue(property, out var member) == true && member is OpenApiSchema collection)
            collection.MaxItems = maximum;
    }

    private static HttpContractError ModuleError(int status, string code, string? field = null) => new(status, code, field,
        HelpdeskTexts.Get(code, CultureInfo.GetCultureInfo("es")), HelpdeskTexts.Get(code, CultureInfo.GetCultureInfo("en")));
}
