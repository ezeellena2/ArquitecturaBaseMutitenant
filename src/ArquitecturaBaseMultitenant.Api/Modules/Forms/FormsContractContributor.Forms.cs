using System.Globalization;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.OpenApi;
using FormsPermissions = ArquitecturaBaseMultitenant.Domain.Authorization.Permissions.Forms;
using PlatformPermissions = ArquitecturaBaseMultitenant.Domain.Authorization.PlatformPermissions;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed partial class FormsContractContributor
{
    private const string FormsPrefix = "/api/organization/forms";
    private const string OrganizationSettings = FormsPrefix + "/settings";
    private const string PlatformSettings = "/api/platform/forms/settings";
    private const string PrefixPattern = "^[A-Z][A-Z0-9]{0,11}$";

    private static readonly string[] WhatsAppFormSendPaths =
    [
        "/api/organization/whatsapp/customers/conversations/{id}/forms",
        "/api/organization/whatsapp/internal/conversations/{id}/forms",
    ];

    private static void DescribeFormSchemas(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (Property(schemas, "CreateFormHttpRequest", "prefix") is { } createPrefix) createPrefix.Pattern = PrefixPattern;
        if (Property(schemas, "UpdateFormDraftHttpRequest", "prefix") is { } updatePrefix) updatePrefix.Pattern = PrefixPattern;
        if (Property(schemas, "CopyFormHttpRequest", "prefix") is { } copyPrefix) copyPrefix.Pattern = PrefixPattern;
        if (schemas.TryGetValue("FormRecordChoiceFieldResponse", out var choiceField) && choiceField is OpenApiSchema choiceFieldSchema
            && choiceFieldSchema.Properties is not null)
        {
            choiceFieldSchema.Properties["value"] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Boolean };
        }
        foreach (var holder in new[] { "FormRecordRowResponse", "FormRecordDetailResponse" })
        {
            if (Property(schemas, holder, "values") is { } values)
            {
                values.AdditionalProperties = new OpenApiSchema
                {
                    OneOf =
                    [
                        new OpenApiSchema { Type = JsonSchemaType.Null },
                        new OpenApiSchemaReference("FormRecordValueResponse", document),
                    ],
                };
            }
        }
        if (Property(schemas, "FormRecordDetailResponse", "conversationInbox") is { } conversationInbox)
            conversationInbox.Enum = [JsonValue.Create("customers")!, JsonValue.Create("internal")!, null!];
        if (Property(schemas, "UpdateFormDashboardSettingsHttpRequest", "countBy") is { } requestCountBy)
            requestCountBy.MaxProperties = FormLimits.MaxDashboardSettingKeys;
        if (Property(schemas, "FormDashboardSettingsResponse", "countBy") is { } responseCountBy)
            responseCountBy.MaxProperties = FormLimits.MaxDashboardSettingKeys;
        if (Property(schemas, "SearchFormRecordsHttpRequest", "pageSize") is { } searchPageSize)
            searchPageSize.Enum = [.. PagedRequest.AllowedPageSizes.Select(size => (JsonNode)JsonValue.Create(size)!), null!];
        if (Property(schemas, "FormRecordFacetOptionsHttpRequest", "pageSize") is { } facetPageSize)
            facetPageSize.Enum = [.. PagedRequest.AllowedPageSizes.Select(size => (JsonNode)JsonValue.Create(size)!), null!];
        DescribeFileSettingsSchema(schemas);
        // Ambos valores deben venir incluso para quitar el emoji. Las consultas conservan sus campos opcionales.
        if (schemas.TryGetValue("ChangeFormIconHttpRequest", out var body) && body is OpenApiSchema change)
            change.Required = new HashSet<string>(StringComparer.Ordinal) { "icon", "expectedIcon", "version" };
        if (schemas.TryGetValue("FormIconResponse", out var receipt) && receipt is OpenApiSchema saved)
            saved.Required = new HashSet<string>(StringComparer.Ordinal) { "id", "icon", "version" };
        DescribeLogicSchemas(document, schemas);
        DescribeEntrySchemas(document, schemas);
        DescribeFolderSchemas(schemas);
    }

    private static void DescribeFileSettingsSchema(IDictionary<string, IOpenApiSchema> schemas)
    {
        const string requestName = "UpdateFormSettingsHttpRequest";
        if (!schemas.TryGetValue(requestName, out var candidate) || candidate is not OpenApiSchema settings) return;
        settings.Required = new HashSet<string>(StringComparer.Ordinal) { "maxFileMiB", "version" };
        if (Property(schemas, requestName, "maxFileMiB") is { } maxFileMiB)
        {
            maxFileMiB.Type = JsonSchemaType.Integer;
            maxFileMiB.Minimum = "1";
            maxFileMiB.Maximum = "25";
        }
        var minimums = FormDocumentLimits.Minimums;
        var maximums = FormDocumentLimits.Maximums;
        DocumentLimit("loadsPerSpreadsheet", minimums.LoadsPerSpreadsheet, maximums.LoadsPerSpreadsheet);
        DocumentLimit("pdfPages", minimums.PdfPages, maximums.PdfPages);
        DocumentLimit("rereadsPerPersonPerDay", minimums.RereadsPerPersonPerDay, maximums.RereadsPerPersonPerDay);
        DocumentLimit("similarDocumentsToSuggest", minimums.SimilarDocumentsToSuggest, maximums.SimilarDocumentsToSuggest);
        DocumentLimit("proposedExpiryDays", minimums.ProposedExpiryDays, maximums.ProposedExpiryDays);
        DocumentLimit("discardedRetentionDays", minimums.DiscardedRetentionDays, maximums.DiscardedRetentionDays);

        void DocumentLimit(string name, int minimum, int maximum)
        {
            if (Property(schemas, requestName, name) is not { } field) return;
            field.Type = JsonSchemaType.Integer | JsonSchemaType.Null;
            field.Minimum = VersionWireFormatter.Format(minimum);
            field.Maximum = VersionWireFormatter.Format(maximum);
        }

        if (Property(schemas, requestName, "version") is { } version)
        {
            version.Type = JsonSchemaType.Integer;
            version.Minimum = "0";
            version.Maximum = "4294967295";
        }
    }

    private static void DescribeFormsProblemProperties(OpenApiDocument document, IDictionary<string, IOpenApiSchema> properties)
    {
        properties["limit"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };
        properties["length"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" };
        properties[FormPublicationErrors.PublicationIdKey] = new OpenApiSchema
        {
            Type = JsonSchemaType.String | JsonSchemaType.Null,
            Format = "uuid",
        };
        properties[FormDefinitionErrors.MissingFormIdsKey] = new OpenApiSchema
        {
            Type = JsonSchemaType.Array | JsonSchemaType.Null,
            MaxItems = FormFolderLimits.MaxBatchFormIds,
            Items = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
        };
        properties["forms"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Array | JsonSchemaType.Null,
            MaxItems = FormCatalogLimits.MaxFieldUsages,
            Items = new OpenApiSchemaReference("FormCatalogFieldUsage", document),
        };
        properties["issues"] = new OpenApiSchema
        {
            Type = JsonSchemaType.Array | JsonSchemaType.Null,
            MaxItems = FormLimits.MaxPublicationIssues,
            Items = new OpenApiSchemaReference("FormPublicationIssueResponse", document),
        };
    }

    private static void DescribeFormsOperations(OpenApiDocument document)
    {
        foreach (var (path, item) in document.Paths.Where(pair => IsFormDefinitionPath(pair.Key) || pair.Key == PlatformSettings))
            foreach (var (method, operation) in item.Operations ?? [])
            {
                if (WorkflowPermission(path) is not null || IsAssistantFormsOperation(path) || DocumentPermissions(path, method).Length != 0)
                    continue;
                var platform = path == PlatformSettings;
                var idempotent = IsFormsIdempotent(path, method);
                var sharedPath = SharedRecordPath(path);
                var errors = FormRouteErrors(sharedPath, method);
                AddEntryErrors(path, method, errors);
                if (operation.Responses?.ContainsKey("501") == true)
                    errors.Add(HttpContractDocumentation.CoreError(501, ContractErrors.NotImplementedCode));
                var context = platform
                    ? "Configuración de Formularios de Plataforma."
                    : "Formularios y respuestas de la organización (E14, E15 y E17). La organización sale del token; un formulario o respuesta ajenos, borrados o con forms apagada responden 404.";
                var description = FormRouteDescription(path);
                if (description.Length == 0)
                    description = FormDescription(sharedPath, method) + FormLogicDescription(sharedPath, method);
                if (path.Contains(OwnRecordsSegment, StringComparison.Ordinal))
                    description += " Solo respuestas propias de quien consulta y sus archivos; cualquier respuesta ajena devuelve 404.";
                if (path.EndsWith("/records/export", StringComparison.Ordinal))
                    description += " App aparece en Canal. Una pregunta de ubicación exporta latitud, longitud y precisión.";
                if (sharedPath.EndsWith("/records/{recordId}", StringComparison.Ordinal))
                    description += " Para la carga en la app, enteredBy indica quién y cuándo. El detalle incluye el punto y los momentos de pedido, recepción u omisión de ubicación cuando corresponden.";
                HttpContractDocumentation.Describe(document, path, method, context + " " + description, errors,
                    idempotent: idempotent, authenticated: true);
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create(platform ? "platform" : "business")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(new JsonArray(JsonValue.Create(FormPermission(path, method))));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create(platform ? "installed-management" : "feature:forms")!);
                if (idempotent) operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create(
                    path == EntrySubmitPath ? nameof(Idempotency.IdempotencyMode.DurableReference) : "BufferedJson")!);
                if (path.EndsWith("/preview", StringComparison.Ordinal)
                    && operation.Responses?.TryGetValue("200", out var previewResponse) == true
                    && previewResponse is OpenApiResponse editable)
                {
                    editable.Headers ??= new Dictionary<string, IOpenApiHeader>();
                    editable.Headers["Cache-Control"] = new OpenApiHeader
                    {
                        Description = "no-store: el navegador no guarda el enlace temporal de la vista oficial.",
                        Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("no-store")!] },
                    };
                }
                if (path.EndsWith("/records/export", StringComparison.Ordinal)
                    && operation.Responses?.TryGetValue("200", out var exportResponse) == true
                    && exportResponse is OpenApiResponse file)
                    DescribeFileHeaders(file);
                if (IsRecordFilePath(sharedPath))
                    HttpFileContractDocumentation.Describe(operation, thumbnail: path.EndsWith("/thumbnail", StringComparison.Ordinal));
                DescribeEntryOperation(document, path, method, operation);
                DescribeWorkflowChanges(document, path, method, operation);
                foreach (var response in operation.Responses?.Values.AsEnumerable() ?? [])
                    if (response.Content?.ContainsKey("application/json") == true)
                    { response.Content.Remove("text/plain"); response.Content.Remove("text/json"); }
            }

        // Los errores de la oferta al mandar un formulario desde una conversación de WhatsApp (E14, K1): Forms los aporta sin que WhatsApp nombre su dominio.
        var offerErrors = new[]
        {
            FormTextError(409, FormOfferErrors.TooManyOptionsCode),
            FormTextError(409, FormOfferErrors.TooFewOptionsCode),
            FormTextError(409, FormOfferErrors.NoOptionsCode),
            FormTextError(409, FormOfferErrors.CatalogUnavailableCode),
            FormTextError(409, FormOfferErrors.PresentationInvalidCode),
            FormTextError(409, FormOfferErrors.RecipientDataMissingCode),
            FormTextError(409, FormOfferErrors.FilterUnavailableCode),
            FormTextError(409, FormOfferErrors.NotForCustomersCode),
        };
        foreach (var sendPath in WhatsAppFormSendPaths)
            HttpContractDocumentation.AddErrors(document, sendPath, HttpMethod.Post, offerErrors);
    }

    /// <summary>
    /// El archivo de las respuestas (E15, B8 y B11), como lo sirve <c>StoredFileResults</c>: adjunto, con su nombre en UTF-8, sin
    /// guardarse en el navegador ni adivinar su tipo.
    /// </summary>
    private static void DescribeFileHeaders(OpenApiResponse response)
    {
        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
        response.Headers["Content-Disposition"] = new OpenApiHeader
        {
            Description = "attachment, con el nombre <formulario>-<aaaa-mm-dd>.xlsx en la zona de quien exporta, también en UTF-8 (filename*).",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String },
        };
        response.Headers["Cache-Control"] = new OpenApiHeader
        {
            Description = "no-store: el navegador no guarda las respuestas exportadas.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("no-store")!] },
        };
        response.Headers["X-Content-Type-Options"] = new OpenApiHeader
        {
            Description = "nosniff: el navegador no adivina el tipo del archivo.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Enum = [JsonValue.Create("nosniff")!] },
        };
    }

    private static bool IsFormDefinitionPath(string path) =>
        path == FormsPrefix || path.StartsWith(FormsPrefix + "/", StringComparison.Ordinal)
            && !path.StartsWith(Prefix, StringComparison.Ordinal) && !IsPersonDataPath(path)
            && !IsLibraryPath(path[FormsPrefix.Length..]) && !IsFolderPath(path);

    private static bool IsRecordFilePath(string path) => path.Contains("/records/{recordId}/files/{fileId}/", StringComparison.Ordinal);

    /// <summary>Solo los POST con 201 o 202 llevan Idempotency-Key (el alta, publicar y copiar, E17); las búsquedas y lecturas de respuestas (E15), publication-checks/check/resolution/discard y dar de baja (E17) responden 200 y no la llevan.</summary>
    private static bool IsFormsIdempotent(string path, HttpMethod method) =>
        method == HttpMethod.Post && (path == FormsPrefix || path.EndsWith("/publications", StringComparison.Ordinal)
            || path.EndsWith("/copies", StringComparison.Ordinal) || path == EntrySubmitPath);

    private static string FormPermission(string path, HttpMethod method) => path switch
    {
        FormIconPath => FormsPermissions.Manage,
        PlatformSettings => PlatformPermissions.Settings.Manage,
        OrganizationSettings when method == HttpMethod.Put => FormsPermissions.Manage,
        _ when IsEntryPath(path) => FormsPermissions.RecordsCreate,
        _ => FormDefinitionPermission(path, method),
    };

    private static string FormDefinitionPermission(string path, HttpMethod method) =>
        path.EndsWith("/records/export", StringComparison.Ordinal)
            ? FormsPermissions.RecordsExport
            : path == FormsPrefix + "/overview"
                || path.Contains("/records/", StringComparison.Ordinal)
                || path.EndsWith("/dashboard-settings", StringComparison.Ordinal)
                ? FormsPermissions.RecordsRead
                : path == FormsPrefix && method == HttpMethod.Post || path.EndsWith("/draft", StringComparison.Ordinal)
                    || method == HttpMethod.Delete
                    || path.EndsWith("/copy-proposal", StringComparison.Ordinal)
                    || path.EndsWith("/copies", StringComparison.Ordinal)
                    ? FormsPermissions.Manage
                    : path.EndsWith("/publication-checks", StringComparison.Ordinal)
                        || path.EndsWith("/publications", StringComparison.Ordinal) && method == HttpMethod.Post
                        || path.EndsWith("/check", StringComparison.Ordinal)
                        || path.EndsWith("/resolution", StringComparison.Ordinal)
                        || path.EndsWith("/discard", StringComparison.Ordinal)
                        || path.EndsWith("/deactivation", StringComparison.Ordinal)
                        ? FormsPermissions.Publish
                        : FormsPermissions.Read;

    private const string FormIconPath = FormsPrefix + "/{id}/icon";
    private const string IconDescription = "Cambia un emoji o lo quita con icon nulo. Requiere expectedIcon, incluso nulo, "
        + "y la versión vigente del recurso. Ante conflicto, releer y volver a confirmar. Solo con edición habilitada.";

    private static List<HttpContractError> FormRouteErrors(string path, HttpMethod method) =>
        path == FormIconPath ? IconErrors(catalog: false) : FormErrors(path, method);

    private static string FormRouteDescription(string path) =>
        path == FormIconPath ? IconDescription : EntryDescription(path);

    private static List<HttpContractError> IconErrors(bool catalog)
    {
        var errors = new List<HttpContractError>
        {
            HttpContractDocumentation.CoreError(400, "Validation.Failed"),
            HttpContractDocumentation.CoreError(401, "Http.Unauthorized"),
            HttpContractDocumentation.CoreError(403, "Http.Forbidden"),
            HttpContractDocumentation.CoreError(403, "Legal.AcceptanceRequired"),
            HttpContractDocumentation.CoreError(404, "Http.NotFound"),
            FormTextError(404, catalog ? FormCatalogErrors.NotFoundCode : FormDefinitionErrors.NotFoundCode),
            HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"),
            FormTextError(409, catalog ? FormCatalogErrors.InactiveCode : FormDefinitionErrors.AlreadyDeactivatedCode),
            HttpContractDocumentation.CoreError(500, "General.Unexpected"),
        };
        if (catalog) errors.Add(FormTextError(409, FormCatalogErrors.ApprovalPendingCode));
        return errors;
    }

    private static List<HttpContractError> FormErrors(string path, HttpMethod method)
    {
        var errors = new List<HttpContractError>
        {
            HttpContractDocumentation.CoreError(401, "Http.Unauthorized"),
            HttpContractDocumentation.CoreError(403, "Http.Forbidden"),
            HttpContractDocumentation.CoreError(403, "Legal.AcceptanceRequired"),
            HttpContractDocumentation.CoreError(404, "Http.NotFound"),
            HttpContractDocumentation.CoreError(500, "General.Unexpected"),
        };
        void Add(int status, string code, string? field = null) => errors.Add(FormTextError(status, code, field));

        var list = path == FormsPrefix && method == HttpMethod.Get;
        var overview = path == FormsPrefix + "/overview" && method == HttpMethod.Get;
        var create = path == FormsPrefix && method == HttpMethod.Post;
        var updateDraft = path.EndsWith("/draft", StringComparison.Ordinal) && method == HttpMethod.Put;
        var createPublication = path.EndsWith("/publications", StringComparison.Ordinal) && method == HttpMethod.Post;
        var getPublication = path.EndsWith("/publications/{publicationId}", StringComparison.Ordinal) && method == HttpMethod.Get;
        var refreshPublication = path.EndsWith("/check", StringComparison.Ordinal);
        var resolvePublication = path.EndsWith("/resolution", StringComparison.Ordinal);
        var discardPublication = path.EndsWith("/discard", StringComparison.Ordinal);
        var preview = path.EndsWith("/preview", StringComparison.Ordinal);
        var recordSearch = path.EndsWith("/records/search", StringComparison.Ordinal);
        var recordFacets = path.EndsWith("/records/facets", StringComparison.Ordinal);
        var recordFacetOptions = path.EndsWith("/records/facet-options", StringComparison.Ordinal);
        var recordDetail = path.EndsWith("/records/{recordId}", StringComparison.Ordinal) && method == HttpMethod.Get;
        var recordNavigation = path.EndsWith("/records/{recordId}/navigation", StringComparison.Ordinal);
        var recordExport = path.EndsWith("/records/export", StringComparison.Ordinal);
        var recordDashboard = path.EndsWith("/records/dashboard", StringComparison.Ordinal);
        var updateDashboardSettings = path.EndsWith("/dashboard-settings", StringComparison.Ordinal) && method == HttpMethod.Put;
        var deactivate = path.EndsWith("/deactivation", StringComparison.Ordinal);
        var remove = method == HttpMethod.Delete;
        var copy = path.EndsWith("/copies", StringComparison.Ordinal);
        var filteredRecords = recordSearch || recordFacets || recordFacetOptions || recordNavigation || recordExport || recordDashboard;

        if (list || overview || create || updateDraft || createPublication || resolvePublication || filteredRecords || updateDashboardSettings || copy)
            errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        if (remove) errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed", "version"));
        if (IsFormsIdempotent(path, method))
            errors.AddRange([HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"),
                HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"), HttpContractDocumentation.CoreError(409, "Request.InProgress")]);
        if (updateDraft || remove) errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
        AddFileSettingsErrors(path, method, createPublication, errors);
        if (create || updateDraft)
        {
            errors.Add(HttpContractDocumentation.CoreError(413, ApiErrorCodes.InvalidRequest));
            Add(409, FormDefinitionErrors.PrefixTakenCode, "prefix");
            if (updateDraft) Add(409, FormDefinitionErrors.PrefixLockedCode, "prefix");
            if (updateDraft) Add(400, FormDraftErrors.ReadingInvalidCode, "reading");
            Add(400, FormDefinitionErrors.PrefixInvalidCode, "prefix");
            Add(400, FormDraftErrors.QuestionInvalidCode, "questions.{i}");
            Add(400, FormDraftErrors.TooManyQuestionsCode, "questions");
            Add(400, FormDraftErrors.TooManyOptionsCode, "questions.{i}.options");
            Add(400, FormDraftErrors.CatalogUnavailableCode, "questions.{i}.catalogId");
            Add(400, FormDraftErrors.RecipientFilterInvalidCode, "questions.{i}.recipientFilters.{j}");
            Add(400, FormDraftErrors.RecipientFilterForCustomersCode, "questions.{i}");
            Add(400, FormDraftErrors.ConditionInvalidCode, "questions.{i}.visibleIf.{j}");
            Add(400, FormDraftErrors.FormulaInvalidCode, "questions.{i}.calculation");
            Add(400, FormDraftErrors.RowsInvalidCode, "questions.{i}.rows");
        }
        if (createPublication)
        {
            errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict"));
            Add(409, FormPublicationErrors.DraftChangedCode);
            Add(409, FormPublicationErrors.InProgressCode);
            Add(409, FormPublicationErrors.NothingToPublishCode);
            Add(400, FormPublicationErrors.IncompleteCode);
            Add(400, FormPublicationErrors.ChannelIssuesCode);
            Add(503, FormPublicationErrors.ChannelUnavailableCode);
            Add(400, FormDraftErrors.QuestionInvalidCode, "questions.{i}");
            Add(400, FormDraftErrors.CatalogUnavailableCode, "questions.{i}.catalogId");
            Add(400, FormDraftErrors.CatalogTooLargeCode, "questions.{i}.catalogId");
            Add(400, FormDraftErrors.CatalogPresentationInvalidCode, "questions.{i}.presentation");
            Add(400, FormDraftErrors.RecipientFilterInvalidCode, "questions.{i}.recipientFilters.{j}");
            Add(400, FormDraftErrors.RecipientFilterForCustomersCode, "questions.{i}");
        }
        if (getPublication || refreshPublication || resolvePublication || discardPublication)
            Add(404, FormPublicationErrors.NotFoundCode);
        if (refreshPublication || preview)
            Add(429, FormPublicationErrors.MetaTooManyCallsCode);
        if (resolvePublication) Add(409, FormPublicationErrors.NotResolvableCode);
        if (discardPublication) Add(409, FormPublicationErrors.NotDiscardableCode);
        if (preview) Add(404, FormPublicationErrors.PreviewNotAvailableCode);
        if (filteredRecords) Add(400, FormRecordFilterErrors.InvalidCode, "conditions.{i}");
        if (recordDetail || recordNavigation) Add(404, FormRecordErrors.NotFoundCode);
        if (recordExport)
        {
            Add(409, FormRecordExportErrors.TooManyCode);
            Add(409, FormRecordExportErrors.TooManyRowsCode);
            Add(409, FormRecordExportErrors.BusyCode);
            Add(429, FormRecordExportErrors.TooManyAtOnceCode);
            Add(503, FormRecordExportErrors.TimedOutCode);
        }
        if (updateDashboardSettings) Add(400, FormDashboardErrors.SettingsInvalidCode, "hiddenCards");
        if (deactivate)
        {
            Add(409, FormDefinitionErrors.AlreadyDeactivatedCode);
            Add(409, FormDefinitionErrors.NotPublishedCode);
            Add(409, FormPublicationErrors.InProgressCode);
        }
        if (remove)
        {
            Add(409, FormDefinitionErrors.HasRecordsCode);
            Add(409, FormDefinitionErrors.HasOpenSendsCode);
            Add(409, FormPublicationErrors.InProgressCode);
        }
        if (copy)
        {
            Add(400, FormDefinitionErrors.PrefixInvalidCode, "prefix");
            Add(409, FormDefinitionErrors.PrefixTakenCode, "prefix");
        }
        return errors;
    }

    private static void AddFileSettingsErrors(string path, HttpMethod method, bool createPublication, List<HttpContractError> errors)
    {
        if (path.Contains("{id}", StringComparison.Ordinal))
            errors.Add(FormTextError(404, IsRecordFilePath(path) ? FormRecordErrors.FileNotFoundCode : FormDefinitionErrors.NotFoundCode));
        if ((path == OrganizationSettings || path == PlatformSettings) && method == HttpMethod.Put)
        {
            errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
            errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
            errors.Add(FormTextError(400, FormSettingsErrors.InvalidCode, "maxFileMiB"));
        }
        if (createPublication || path.EndsWith("/publication-checks", StringComparison.Ordinal) && method == HttpMethod.Post)
        {
            errors.Add(FormTextError(400, FormDraftErrors.TooManyFilesCode, "questions"));
            errors.Add(FormTextError(503, FormPublicationErrors.FilesUnavailableCode));
        }
    }

    private static HttpContractError FormTextError(int status, string code, string? field = null) =>
        new(status, code, field,
            Resources.GetString(code, CultureInfo.GetCultureInfo("es")) ?? code,
            Resources.GetString(code, CultureInfo.GetCultureInfo("en")) ?? code);

    private static string FormDescription(string path, HttpMethod method)
    {
        if (path == FormsPrefix) return method == HttpMethod.Get
            ? "Listado paginado (10 por defecto; 20, 50 o 100) con search, status (All, los activos; Published, Drafts o Deactivated, E17) y sort por name, questionCount, status, updatedAtUtc, recordCount, lastRecordNumber o lastRecordAtUtc, con - delante el otro sentido (264); sort=status pone los dados de baja al final. recordCount y lastRecord son null sin formrecords.read. Cada fila suma deactivatedAtUtc, hasRecords (LastRecordNumber > 0), openSends en una publicada o dada de baja (null en un borrador) y retirement en una dada de baja (E17)."
            : "Alta con el primer borrador y Location; sin prefix, el servidor propone uno libre a partir del nombre.";
        if (path == FormsPrefix + "/overview")
            return "Listado paginado de formularios publicados para quien tiene formrecords.read sin forms.read (E15, 79): devuelve el nombre de la versión activa y sort por name, recordCount, lastRecordNumber o lastRecordAtUtc, con - delante el otro sentido. status es Active por omisión o Deactivated, y cada fila suma deactivatedAtUtc (E17).";
        if (path == PlatformSettings || path == OrganizationSettings) return method == HttpMethod.Get
            ? "Devuelve el máximo por archivo en MiB y su versión. Sin fila, versión 0. En la organización también devuelve el máximo de Plataforma."
            : "Guarda maxFileMiB con la versión leída y devuelve la versión nueva. Un cambio concurrente devuelve 409.";
        if (IsRecordFilePath(path)) return path.EndsWith("/thumbnail", StringComparison.Ordinal)
            ? "Miniatura JPEG en línea de un archivo de una respuesta."
            : "Original de un archivo de una respuesta, en línea si es foto y como adjunto si es documento.";
        if (path.EndsWith("/filter-counts", StringComparison.Ordinal)) return "{all, deactivated}: los activos y los dados de baja que dice el resumen del listado (262, E17).";
        if (path.EndsWith("/draft", StringComparison.Ordinal)) return "Guarda el borrador con concurrencia optimista (version) y devuelve la versión nueva y las identidades emitidas en el mismo orden. Una pregunta «De un catálogo» puede traer recipientFilters (E16), con mode fixed, recipient o answer. answer usa sourceFieldId (E20). Al leer vuelven con fieldName, personDataName y valueLabel.";
        if (path.EndsWith("/publication-checks", StringComparison.Ordinal)) return "Comprueba qué se publica en el diálogo sin escribir nada (T8 y T25): devuelve contentHash, canPublish, nextVersionNumber, issues, changes y warnings (E16): MaxOptionsPerRecipient (solo si pasa el límite) y NoOptionsForRecipients (si da cero, 157) con max y maxLabel, PeopleWithoutData con people y dataName, y NotForCustomers. Un cambio de filtro cuenta como una pregunta cambiada en changes. nextRecordNumber es la próxima respuesta, armada como displayNumber (E17), y sobre un formulario dado de baja no hay NothingToPublish: publicarlo es reactivarlo, y reactivates lo dice.";
        if (path.EndsWith("/publications", StringComparison.Ordinal)) return "Publica en la app (200 Published) o acepta el trabajo de publicación en WhatsApp (202) con el contentHash comprobado y el Idempotency-Key. La misma clave devuelve la misma publicación («Repetir el mismo intento»). Sobre un formulario dado de baja, reactiva: sella una versión nueva aunque el borrador no cambie, y sigue de baja hasta que la versión se activa (E17). reactivate (ausente es false) repite el reactivates del chequeo: si no coincide con la baja, 409 General.ConcurrencyConflict antes que cualquier otra regla.";
        if (path.EndsWith("/publications/{publicationId}", StringComparison.Ordinal)) return "Estado actual de una publicación en WhatsApp.";
        if (path.EndsWith("/check", StringComparison.Ordinal)) return "«Consultar publicación»: le pregunta el estado a Meta sin repetir un POST ni pedir Idempotency-Key.";
        if (path.EndsWith("/resolution", StringComparison.Ordinal)) return "«Salió» o «No salió» sobre una publicación en NeedsReview (175); lo protege el estado, sin version ni Idempotency-Key.";
        if (path.EndsWith("/discard", StringComparison.Ordinal)) return "«Descartar esta publicación» sobre una en Unconfirmed (225); lo protege el estado, sin version ni Idempotency-Key.";
        if (path.EndsWith("/preview", StringComparison.Ordinal)) return "Enlace interactivo temporal de la vista oficial de Meta (176), con Cache-Control: no-store.";
        if (path.EndsWith("/records/columns", StringComparison.Ordinal)) return "Columnas y subcolumnas selladas de la planilla de respuestas en orden activo y retiradas, versiones publicadas y etiquetas de textos largos (E15, precisión 1).";
        if (path.EndsWith("/records/search", StringComparison.Ordinal)) return "Planilla paginada de respuestas con filtros privados y orden en el cuerpo JSON, sin escribir nada (E15, precisiones 2, 5, 6 y 8).";
        if (path.EndsWith("/records/facets", StringComparison.Ordinal)) return "Conteos y primeras 20 opciones de cada dimensión visible de filtro, ignorando en cada una su propio filtro (E15, precisión 7).";
        if (path.EndsWith("/records/facet-options", StringComparison.Ordinal)) return "Página buscable de opciones de una dimensión de faceta de respuestas (E15, precisión 7).";
        if (path.EndsWith("/records/{recordId}/navigation", StringComparison.Ordinal)) return "Respuesta anterior, siguiente y posición bajo los filtros y el orden activos, en una consulta (E15, precisión 4).";
        if (path.EndsWith("/records/{recordId}", StringComparison.Ordinal)) return "Detalle de la respuesta con la forma de la versión en que se cargó, quién la mandó y, con permiso de su bandeja, conversationId y conversationInbox (E15, 266 y precisión 10).";
        if (path.EndsWith("/records/export", StringComparison.Ordinal)) return "XLSX de hasta 10.000 respuestas con los filtros y el orden activos, en el carril de barrera Records (E15, precisión 9).";
        if (path.EndsWith("/records/dashboard", StringComparison.Ordinal)) return "Tablero de respuestas agrupado en SQL en la zona horaria de quien consulta, hasta 366 períodos (E15, precisión 9).";
        if (path.EndsWith("/dashboard-settings", StringComparison.Ordinal)) return method == HttpMethod.Get
            ? "Ajustes personales del tablero (tarjetas ocultas y qué cuenta cada una) para quien consulta."
            : "Reemplaza los ajustes personales del tablero por formulario sin versión (hasta 100 claves entre hiddenCards y countBy).";
        if (path.EndsWith("/lifecycle", StringComparison.Ordinal)) return "Lo que muestran los diálogos de dar de baja y de borrar, leído al abrirlos (E17): openSends (sesiones vigentes y respuestas recibidas a tiempo sin capturar), lastExpiresAtUtc (el vencimiento más lejano), recordCount (null sin formrecords.read) y retirement {state: Pending, Uncertain, Deprecated o NeedsAttention, deprecatedAtUtc}, solo de un dado de baja que tuvo un Flow.";
        if (path.EndsWith("/deactivation", StringComparison.Ordinal)) return "Dar de baja (E17): sin cuerpo, sin version ni Idempotency-Key; lo protege el estado, y dos a la vez dan AlreadyDeactivated. Deja de ofrecerse en WhatsApp y los envíos abiertos se siguen recibiendo. Devuelve {deactivatedAtUtc}.";
        if (path.EndsWith("/copy-proposal", StringComparison.Ordinal)) return "Propone copiar (E17): name es «<nombre> (copia)» en la cultura del pedido, cortado con «…» para entrar en 80, y prefix el primer prefijo libre desde el original (VIS2, VIS3…), contando los borrados.";
        if (path.EndsWith("/copies", StringComparison.Ordinal)) return "Copiar (E17) con {name, prefix} e Idempotency-Key: un formulario nuevo en borrador con el borrador idéntico al del original (identidades, catálogos, presentación, filtros por destinatario, títulos, para quién es y botón), sin versiones, publicaciones ni respuestas. Devuelve 201 con el detalle y Location.";
        if (method == HttpMethod.Delete) return "Borrar (E17) con ?version=: sin respuestas (HasRecords), sin envíos abiertos (HasOpenSends) ni publicación en curso. El borrado es lógico y el prefijo queda reservado; después el formulario responde Forms.Definition.NotFound.";
        return "Detalle del formulario con su borrador, su versión activa, la última publicación y los permisos de quien consulta. Suma deactivated {byName, atUtc} si está dado de baja, hasRecords y retirement (E17).";
    }
}
