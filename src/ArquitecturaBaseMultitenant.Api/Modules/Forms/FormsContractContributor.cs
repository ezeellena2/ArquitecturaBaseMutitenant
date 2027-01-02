using System.Globalization;
using System.Resources;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.OpenApi;
using FormsPermissions = ArquitecturaBaseMultitenant.Domain.Authorization.Permissions.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>
/// Documenta las rutas de Formularios, sus catálogos y los datos de las personas (E12 a E16): acceso, permiso, módulo, errores con
/// sus textos y los topes de las listas.
/// </summary>
internal sealed partial class FormsContractContributor : IHttpContractContributor
{
    private const string Prefix = "/api/organization/forms/catalogs";
    private static readonly ResourceManager Resources = new("ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources.FormsTexts", typeof(FormCatalogRow).Assembly);

    private static readonly (string Schema, string Property, int MaxItems)[] Bounds =
    [
        ("FormCatalogResponse", "roles", FormCatalogLimits.MaxFilterReferences), ("FormCatalogResponse", "companies", FormCatalogLimits.MaxFilterReferences),
        ("FormCatalogFilters", "conditions", FormCatalogLimits.MaxConditions), ("FormCatalogCondition", "values", FormCatalogLimits.MaxConditionValues),
        ("FormCatalogFiltersHttpInput", "conditions", FormCatalogLimits.MaxConditions), ("FormCatalogConditionHttpInput", "values", FormCatalogLimits.MaxConditionValues),
        ("FormCatalogSourceResponse", "columns", FormCatalogLimits.MaxSourceColumns), ("FormCatalogSourceColumn", "operators", FormCatalogLimits.MaxColumnOperators),
        ("FormCatalogSampleMemberRow", "companies", FormCatalogLimits.MaxSampleMemberNames), ("FormCatalogSampleMemberRow", "roles", FormCatalogLimits.MaxSampleMemberNames),
        ("FormCatalogSampleContactsResponse", "items", PagedRequest.MaxPageSize),
        ("FormCatalogPreviewResponse", "options", FormCatalogLimits.PreviewOptions),
        ("CreateFormCatalogHttpRequest", "items", FormCatalogLimits.MaxItems), ("UpdateFormCatalogHttpRequest", "items", FormCatalogLimits.MaxItems),
        ("UpdateFormCatalogHttpRequest", "moves", FormCatalogLimits.MaxMoves), ("UpdateFormCatalogHttpRequest", "deleteItems", FormCatalogLimits.MaxDeleteItems),
        ("FormCatalogCreatedResponse", "itemIdentityMap", FormCatalogLimits.MaxItems), ("FormCatalogUpdatedResponse", "itemIdentityMap", FormCatalogLimits.MaxItems),
        ("FormCatalogResponse", "fields", FormCatalogLimits.MaxStoredFields),
        ("FormCatalogPresentationDetail", "title", FormCatalogLimits.MaxPresentationPlaces), ("FormCatalogPresentationDetail", "description", FormCatalogLimits.MaxPresentationPlaces),
        ("FormCatalogPresentationHttpInput", "title", FormCatalogLimits.MaxPresentationPlaces), ("FormCatalogPresentationHttpInput", "description", FormCatalogLimits.MaxPresentationPlaces),
        ("FormCatalogPresentationIssues", "examples", FormCatalogLimits.PresentationExamples),
        ("CreateFormCatalogHttpRequest", "fields", FormCatalogLimits.MaxFields), ("UpdateFormCatalogHttpRequest", "fields", FormCatalogLimits.MaxFields),
        ("UpdateFormCatalogHttpRequest", "confirmedFieldRemovals", FormCatalogLimits.MaxFields),
        ("FormCatalogUpdatedResponse", "fieldIdentityMap", FormCatalogLimits.MaxFields),
        ("FormCatalogFieldDetail", "usedIn", FormCatalogLimits.MaxFieldUsages),
        ("FormDetailResponse", "questions", FormLimits.MaxQuestions + 1), ("FormDetailResponse", "titles", FormLimits.MaxSectionTitles),
        ("FormDraftUpdatedResponse", "questions", FormLimits.MaxQuestions + 1), ("FormDraftUpdatedResponse", "titles", FormLimits.MaxSectionTitles),
        ("FormQuestionResponse", "options", FormLimits.MaxQuestionOptions),
        ("CreateFormHttpRequest", "questions", FormLimits.MaxQuestions + 1), ("CreateFormHttpRequest", "titles", FormLimits.MaxSectionTitles),
        ("UpdateFormDraftHttpRequest", "questions", FormLimits.MaxQuestions + 1), ("UpdateFormDraftHttpRequest", "titles", FormLimits.MaxSectionTitles),
        ("FormQuestionHttpInput", "options", FormLimits.MaxQuestionOptions),
        ("PublicationCheckResponse", "issues", FormLimits.MaxPublicationIssues), ("PublicationCheckResponse", "changes", FormLimits.MaxPublicationChanges),
        ("FormPublicationResponse", "issues", FormLimits.MaxPublicationIssues),
        ("FormDocumentFiltersHttpRequest", "forms", FormLimits.MaxRecordFilterValues),
        ("FormRecordFiltersHttpRequest", "companies", FormLimits.MaxRecordFilterValues),
        ("FormRecordFiltersHttpRequest", "respondents", FormLimits.MaxRecordFilterValues),
        ("FormRecordFiltersHttpRequest", "versions", FormLimits.MaxRecordFilterValues),
        ("FormRecordFiltersHttpRequest", "conditions", FormLimits.MaxRecordFilterConditions),
        ("FormRecordConditionHttpInput", "values", FormLimits.MaxRecordFilterValues),
        ("FormRecordFacetsHttpRequest", "dimensions", FormLimits.MaxFacetDimensions),
        ("ExportFormRecordsHttpRequest", "visibleKeys", FormLimits.MaxVisibleColumnKeys),
        ("UpdateFormDashboardSettingsHttpRequest", "hiddenCards", FormLimits.MaxDashboardSettingKeys),
        ("FormRecordValueResponseFormRecordChoicesValueResponse", "choices", FormLimits.MaxMultiChoiceOptions),
        ("FormRecordValueResponseFormRecordFilesValueResponse", "files", StructuredRecordFileResponse.MaxFilesPerResponse),
        ("FormRecordChoicesValueResponse", "choices", FormLimits.MaxMultiChoiceOptions),
        ("FormRecordChoiceResponse", "fields", FormCatalogLimits.MaxFields),
        ("FormRecordFacetsResponse", "dimensions", FormLimits.MaxFacetDimensions),
        ("FormRecordFacetDimensionResponse", "options", FormLimits.MaxFacetPreviewOptions),
        ("FormRecordDetailResponse", "questions", FormLimits.MaxQuestions),
        ("FormRecordDetailResponse", "titles", FormLimits.MaxSectionTitles),
        ("FormRecordVersionQuestionResponse", "catalogFields", FormCatalogLimits.MaxStoredFields),
        ("FormDashboardResponse", "buckets", FormLimits.MaxDashboardBuckets),
        ("FormDashboardResponse", "numbers", FormLimits.MaxQuestions),
        ("FormDashboardNumberCardResponse", "buckets", FormLimits.MaxDashboardBuckets),
        ("FormDashboardResponse", "choices", FormLimits.MaxQuestions),
        ("FormDashboardChoiceCardResponse", "options", FormLimits.MaxDashboardBreakdownRows),
        ("FormDashboardResponse", "respondents", FormLimits.MaxDashboardBreakdownRows),
        ("FormDashboardSettingsResponse", "hiddenCards", FormLimits.MaxDashboardSettingKeys),
        // Los datos de las personas y los filtros por destinatario (E16).
        ("FormPersonDataRow", "usedBy", FormPersonDataLimits.MaxUsedByNames),
        ("FormMemberPersonDataResponse", "definitions", FormPersonDataLimits.MaxActive),
        ("FormQuestionHttpInput", "recipientFilters", FormRecipientFilterLimits.MaxFilters),
        ("FormQuestionResponse", "recipientFilters", FormRecipientFilterLimits.MaxFilters),
        ("FormCatalogOfferPreviewHttpRequest", "filters", FormRecipientFilterLimits.MaxFilters),
        ("FormCatalogOfferMaximumsHttpRequest", "filters", FormRecipientFilterLimits.MaxFilters),
        ("FormCatalogOfferPreviewResponse", "options", FormRecipientFilterLimits.PreviewOptions),
        ("FormCatalogOfferMaximumsResponse", "peopleWithoutData", FormRecipientFilterLimits.MaxFilters),
        ("PublicationCheckResponse", "warnings", FormRecipientFilterLimits.MaxPublicationWarnings),
        ("FormRecordAssistantOriginResponse", "proposed", FormLimits.MaxQuestions),
        ("FormSuggestion", "conditions", FormSuggestionLimits.Conditions),
        ("FormSuggestion", "mappings", FormSuggestionLimits.Mappings),
        ("FormSuggestionsHttpRequest", "suggestions", FormSuggestionLimits.PerForm),
        ("FormSuggestionsResponse", "suggestions", FormSuggestionLimits.PerForm),
        ("FormSuggestionsResponse", "selectedDestinations", FormSuggestionLimits.PerForm),
        ("FormSuggestionSourceResponse", "questions", FormLimits.MaxQuestions + 1),
        ("FormSuggestionSelectionResponse", "selectedQuestions", FormLimits.MaxQuestions + 1),
        ("FormSuggestionQuestionsResponse", "questions", FormLimits.MaxQuestions + 1),
        ("FormSuggestionQuestionResponse", "sourceQuestionIds", FormLimits.MaxQuestions),
    ];

    // Los topes de una opción y del borrador de un formulario (269): la pantalla los lee del contrato.
    private static readonly (string Schema, string Property, int MaxLength)[] Lengths =
    [
        ("FormCatalogItemHttpInput", "code", FormsTextLimits.OptionCode), ("FormCatalogItemHttpInput", "text", FormsTextLimits.OptionText),
        ("FormCatalogItemHttpInput", "detail", FormsTextLimits.OptionDetail),
        ("ChangeFormIconHttpRequest", "icon", FormIcon.MaxLength), ("ChangeFormIconHttpRequest", "expectedIcon", FormIcon.MaxLength),
        ("FormIconResponse", "icon", FormIcon.MaxLength), ("FormDetailResponse", "icon", FormIcon.MaxLength),
        ("FormSummaryResponse", "icon", FormIcon.MaxLength), ("FormCatalogResponse", "icon", FormIcon.MaxLength),
        ("FormCatalogRow", "icon", FormIcon.MaxLength),
        ("FormCatalogFieldHttpInput", "name", FormsTextLimits.FieldName), ("FormCatalogFieldHttpInput", "key", FormsTextLimits.FieldKey),
        ("CreateFormHttpRequest", "name", FormsTextLimits.FormName), ("CreateFormHttpRequest", "prefix", FormsTextLimits.FormPrefix),
        ("UpdateFormDraftHttpRequest", "name", FormsTextLimits.FormName), ("UpdateFormDraftHttpRequest", "prefix", FormsTextLimits.FormPrefix),
        ("UpdateFormDraftHttpRequest", "offerWhen", Domain.Common.TextLimits.Description),
        ("CopyFormHttpRequest", "name", FormsTextLimits.FormName), ("CopyFormHttpRequest", "prefix", FormsTextLimits.FormPrefix),
        ("FormSectionTitleHttpInput", "text", FormsTextLimits.SectionTitle),
        // La pregunta y sus opciones: ValidationContractContributor no recorre las reglas de ChildRules.
        ("FormQuestionHttpInput", "label", FormsTextLimits.QuestionLabel), ("FormQuestionHttpInput", "help", FormsTextLimits.QuestionHelp),
        ("FormChoiceHttpInput", "label", FormsTextLimits.ChoiceLabel),
        ("FormRecordFiltersHttpRequest", "search", FormsTextLimits.RecordSearch),
        ("FormRecordFacetOptionsHttpRequest", "search", FormsTextLimits.RecordSearch),
        ("CreateFormPersonDataHttpRequest", "name", FormsTextLimits.PersonDataName),
        ("CreateFormPersonDataHttpRequest", "key", FormsTextLimits.PersonDataKey),
        ("UpdateFormPersonDataHttpRequest", "name", FormsTextLimits.PersonDataName),
        ("FormRecipientFilterHttpInput", "value", FormsTextLimits.FieldTextLength),
    ];

    /// <summary>La clave de un campo: nace del nombre, en minúsculas y sin acentos (E13).</summary>
    private const string FieldKeyPattern = "^[a-z][a-z0-9_]{0,39}$";

    public void Describe(OpenApiDocument document)
    {
        if (document.Components?.Schemas is { } schemas)
        {
            foreach (var (schema, property, maxItems) in Bounds)
                if (Property(schemas, schema, property) is { } value) value.MaxItems = maxItems;
            foreach (var (schema, property, maxLength) in Lengths)
                if (Property(schemas, schema, property) is { } value) value.MaxLength = maxLength;
            if (Property(schemas, "FormCatalogConditionHttpInput", "values")?.Items is OpenApiSchema conditionValue)
                conditionValue.MaxLength = FormCatalogLimits.MaxConditionValueLength;
            // Sin restricción llega null: va en el enum, como en los demás enums que aceptan null.
            if (Property(schemas, "FormCatalogSampleContactsResponse", "restrictedReason") is { } sampleReason)
                sampleReason.Enum = [JsonValue.Create(FormCatalogSourceRestrictions.CustomersPermissionRequired)!, null!];
            if (Property(schemas, "FormCatalogPreviewResponse", "restrictedReason") is { } previewReason)
                previewReason.Enum =
                [
                    JsonValue.Create(FormCatalogSourceRestrictions.CustomersPermissionRequired)!,
                    JsonValue.Create(FormCatalogSourceRestrictions.MembersPreviewPermissionRequired)!,
                    null!,
                ];
            DescribeFields(schemas);
            // Los datos de DuplicateCode (n, la opción que ya tiene el código) y de ItemInUse (uses, quién la usa) van en el problema.
            if (schemas.TryGetValue("ProblemDetails", out var problemSchema) && problemSchema is OpenApiSchema problem)
            {
                problem.Properties ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
                problem.Properties["n"] = new OpenApiSchema { Type = JsonSchemaType.Integer | JsonSchemaType.Null, Format = "int32" };
                problem.Properties["uses"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array | JsonSchemaType.Null,
                    Items = new OpenApiSchema { Type = JsonSchemaType.String },
                };
                // Un cambio de tipo o de regla que no entra (E13): cuántas opciones y las primeras, en orden de posición.
                problem.Properties["invalidCount"] = new OpenApiSchema { Type = JsonSchemaType.Integer | JsonSchemaType.Null, Format = "int32" };
                problem.Properties["invalidRows"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Array | JsonSchemaType.Null,
                    MaxItems = FormCatalogLimits.MaxInvalidRows,
                    Items = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Object,
                        Required = new HashSet<string>(StringComparer.Ordinal) { "position", "itemId", "text", "reason" },
                        Properties = new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal)
                        {
                            ["position"] = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int32" },
                            ["itemId"] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
                            ["text"] = new OpenApiSchema { Type = JsonSchemaType.String },
                            ["reason"] = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String,
                                Enum = [JsonValue.Create(FormCatalogInvalidRow.Required), JsonValue.Create(FormCatalogInvalidRow.Range),
                                    JsonValue.Create(FormCatalogInvalidRow.Length), JsonValue.Create(FormCatalogInvalidRow.Invalid)],
                            },
                        },
                    },
                };
                DescribeFormsProblemProperties(document, problem.Properties);
                DescribePersonDataProblemProperties(problem.Properties);
            }
            DescribeFormSchemas(document, schemas);
            DescribeWorkflowSchemas(document, schemas);
            DescribePersonDataSchemas(schemas);
            DescribeLibrarySchemas(document, schemas);
        }

        DescribeFormsOperations(document);
        DescribeWorkflowOperations(document);
        DescribePersonDataOperations(document);
        DescribeLibraryOperations(document);
        DescribeSuggestionsOperations(document);

        foreach (var (path, item) in document.Paths.Where(pair => IsCatalogPath(pair.Key)))
            foreach (var (method, operation) in item.Operations ?? [])
            {
                if (DocumentPermissions(path, method).Length != 0) continue;
                DescribeCatalogOperation(document, path, method, operation);
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create("business")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(new JsonArray(JsonValue.Create(Permission(path, method))));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create("feature:forms")!);
                if (IsIdempotent(path, method)) operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create("BufferedJson")!);
                // El filtro ids de las opciones (E13) y ejemplos (E19): hasta 100, repetido.
                foreach (var parameter in operation.Parameters ?? [])
                    if (parameter.Name == "Ids" && parameter.Schema is OpenApiSchema ids) ids.MaxItems = FormCatalogLimits.MaxItemIds;
                foreach (var response in operation.Responses?.Values.AsEnumerable() ?? [])
                    if (response.Content?.ContainsKey("application/json") == true)
                    { response.Content.Remove("text/plain"); response.Content.Remove("text/json"); }
            }
        DescribeDocumentOperations(document);
    }

    private static bool IsCatalogPath(string path) =>
        path.StartsWith(Prefix, StringComparison.Ordinal) && !IsFolderPath(path);

    /// <summary>Los POST que crean o aplican llevan Idempotency-Key; las vistas previas no escriben y no la llevan.</summary>
    private static bool IsIdempotent(string path, HttpMethod method) =>
        method == HttpMethod.Post && (path == Prefix || path.EndsWith("/imports", StringComparison.Ordinal));

    private static string Permission(string path, HttpMethod method) =>
        path.EndsWith("/used-by", StringComparison.Ordinal) ? FormsPermissions.Read
        : method == HttpMethod.Put || method == HttpMethod.Post && !path.EndsWith("/catalogs/previews", StringComparison.Ordinal)
            && !IsOfferPath(path)
            || path.EndsWith("/deletion", StringComparison.Ordinal)
            || path.Contains("/sources/", StringComparison.Ordinal)
            ? FormsPermissions.CatalogsManage : FormsPermissions.CatalogsRead;

    private static void DescribeCatalogOperation(OpenApiDocument document, string path, HttpMethod method, OpenApiOperation operation)
    {
        if (path == Prefix + "/{id}/icon")
        {
            HttpContractDocumentation.Describe(document, path, method, IconDescription, IconErrors(catalog: true),
                idempotent: false, authenticated: true);
            return;
        }

        var deletion = method == HttpMethod.Delete && path == Prefix + "/{id}/deletion";
        HttpContractDocumentation.Describe(document, path, method,
            "Catálogos de Formularios (E12). La organización sale del token; un catálogo ajeno o con forms apagada es 404. "
            + Description(path, method),
            deletion ? CatalogDeletionErrors(path) : Errors(path, method), idempotent: IsIdempotent(path, method), authenticated: true);
        if (deletion)
            DescribeConflictProperty(document, operation, "reason", LogicEnum(Enum.GetNames<FormCatalogDeletionReason>()));
    }

    private static List<HttpContractError> CatalogDeletionErrors(string path)
    {
        // La confirmación comparte los errores de acceso y existencia de la vista previa.
        var errors = Errors(path, HttpMethod.Get);
        errors.Add(HttpContractDocumentation.CoreError(400, ApiErrorCodes.InvalidRequest));
        errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
        errors.Add(FormTextError(409, FormCatalogErrors.DeletionBlockedCode));
        return errors;
    }

    private static List<HttpContractError> Errors(string path, HttpMethod method)
    {
        var errors = new List<HttpContractError>
        {
            HttpContractDocumentation.CoreError(401, "Http.Unauthorized"),
            HttpContractDocumentation.CoreError(403, "Http.Forbidden"),
            HttpContractDocumentation.CoreError(403, "Legal.AcceptanceRequired"),
            HttpContractDocumentation.CoreError(404, "Http.NotFound"),
            HttpContractDocumentation.CoreError(500, "General.Unexpected"),
        };
        void Add(int status, string code, string? field = null, string? textKey = null) => errors.Add(new HttpContractError(status, code, field,
            Resources.GetString(textKey ?? code, CultureInfo.GetCultureInfo("es")) ?? code, Resources.GetString(textKey ?? code, CultureInfo.GetCultureInfo("en")) ?? code));
        var withId = path.Contains("{id}", StringComparison.Ordinal);
        var create = path == Prefix && method == HttpMethod.Post;
        var update = withId && method == HttpMethod.Put;
        var preview = path.EndsWith("/imports/previews", StringComparison.Ordinal);
        var apply = path.EndsWith("/imports", StringComparison.Ordinal);
        var export = path.EndsWith("/export", StringComparison.Ordinal);
        var filtersPreview = path == Prefix + "/previews";
        var template = path.EndsWith("/template", StringComparison.Ordinal);
        var usedBy = path.EndsWith("/used-by", StringComparison.Ordinal);
        var offerPreview = path.EndsWith("/offer-previews", StringComparison.Ordinal);
        if (!(withId && method == HttpMethod.Get && !path.EndsWith("/items", StringComparison.Ordinal) && !usedBy)
            && !path.EndsWith("/filter-counts", StringComparison.Ordinal)
            && !path.EndsWith("/sources/members", StringComparison.Ordinal))
            // La plantilla solo recibe el tipo: uno que no existe no llega al validador y lo rechaza el binding.
            errors.Add(path.EndsWith("/template", StringComparison.Ordinal)
                ? HttpContractDocumentation.CoreError(400, ApiErrorCodes.InvalidRequest)
                : HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        if (IsIdempotent(path, method))
            errors.AddRange([HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"),
                HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"), HttpContractDocumentation.CoreError(409, "Request.InProgress")]);
        if (update || preview || apply) errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
        if (withId || template) Add(404, FormCatalogErrors.NotFoundCode);
        if (offerPreview) Add(400, FormCatalogErrors.SampleMemberNotFoundCode, "sampleMemberId");
        if (IsOfferPath(path)) Add(400, FormDraftErrors.RecipientFilterInvalidCode, "filters.{j}");
        if (create || update || filtersPreview)
        {
            Add(400, FormCatalogErrors.SampleRequiredCode, "sampleMemberId");
            Add(400, FormCatalogErrors.FiltersInvalidCode, "conditions.{i}");
            Add(400, FormCatalogErrors.SampleMemberNotFoundCode, "sampleMemberId");
            Add(400, FormCatalogErrors.SampleContactNotFoundCode, "sampleContactId");
        }
        if (create || update)
        {
            errors.Add(HttpContractDocumentation.CoreError(413, ApiErrorCodes.InvalidRequest));
            Add(400, FormCatalogErrors.DuplicateCodeCode, "items.{i}.code");
            Add(400, FormCatalogErrors.ValueRequiredCode, "items.{i}.value");
            Add(400, FormCatalogErrors.ValueInvalidCode, "items.{i}.value");
            Add(400, FormCatalogErrors.ItemTextTooLongCode, "items.{i}.text");
            Add(400, FormCatalogErrors.ItemDetailTooLongCode, "items.{i}.detail");
            Add(409, FormCatalogErrors.WrongSourceCode);
            // Los campos de las opciones y la presentación (E13).
            Add(400, FormCatalogErrors.TooManyFieldsCode, "fields");
            Add(400, FormCatalogErrors.FieldKeyDuplicateCode, "fields.{i}.key");
            Add(400, FormCatalogErrors.FieldInvalidCode, "fields.{i}");
            Add(400, FormCatalogErrors.PresentationInvalidCode, "presentation");
        }
        if (update)
        {
            Add(404, FormCatalogErrors.ItemNotFoundCode, "deleteItems.{i}");
            Add(409, FormCatalogErrors.ItemInUseCode, "deleteItems.{i}");
            Add(409, FormCatalogErrors.MoveOutOfRangeCode);
            Add(409, FormCatalogErrors.ApprovalPendingCode);
            Add(409, FormCatalogErrors.InactiveCode);
            Add(409, FormCatalogErrors.TooManyItemsCode);
            Add(400, FormCatalogErrors.FieldRemovalNotConfirmedCode, "fields.{i}");
            Add(400, FormCatalogErrors.FieldTypeNotConvertibleCode, "fields.{i}.type");
            Add(400, FormCatalogErrors.FieldValuesIncompatibleCode, "fields.{i}");
            Add(400, FormCatalogErrors.FieldValuesMissingCode, "fields.{i}.required");
            Add(400, FormCatalogErrors.FieldValueInvalidCode, "items.{i}.fields.{fieldId}");
            Add(400, FormCatalogErrors.FieldValueRequiredCode, "items.{i}.fields.{fieldId}");
            Add(400, FormCatalogErrors.FieldValueDuplicateCode, "items.{i}.fields.{fieldId}");
            Add(409, FormCatalogErrors.SourceInUseCode);
            Add(409, FormCatalogErrors.FieldInUseCode, "fields.{i}");
        }
        if (preview || apply)
        {
            Add(400, FormCatalogImportErrors.FileInvalidCode, "file");
            errors.Add(HttpContractDocumentation.CoreError(408, ApiErrorCodes.InvalidRequest));
            Add(409, FormCatalogImportErrors.BusyCode);
            Add(409, FormCatalogErrors.InactiveCode);
            Add(409, FormCatalogErrors.WrongSourceCode);
            Add(413, FormCatalogImportErrors.FileInvalidCode, "file", FormCatalogImportErrors.FileOverLimitsMessage);
            Add(429, FormCatalogImportErrors.TooManyAtOnceCode);
        }
        if (apply)
        {
            Add(400, FormCatalogImportErrors.ConfirmationRequiredCode);
            Add(409, FormCatalogImportErrors.FileChangedCode);
            Add(409, FormCatalogErrors.TooManyItemsCode);
        }
        if (export)
        {
            errors.Add(HttpContractDocumentation.CoreError(408, ApiErrorCodes.InvalidRequest));
            Add(409, FormCatalogImportErrors.BusyCode);
            Add(409, FormCatalogErrors.WrongSourceCode);
            Add(429, FormCatalogImportErrors.TooManyAtOnceCode);
        }
        return errors;
    }

    private static string Description(string path, HttpMethod method)
    {
        var offerPreview = path.EndsWith("/offer-previews", StringComparison.Ordinal);
        if (path == Prefix) return method == HttpMethod.Get
            ? "Listado paginado (10 por defecto; 20, 50 o 100) con search, source (all, manual, members o contacts), status (all, active o inactive) y sort por name, source, valueType, optionsCount o status, con - delante el otro sentido (264); optionsCount nulo va al final en los dos sentidos y source, valueType y status ordenan por su orden."
            : "Alta con Location: sin tipo, Text; Members con condiciones exige sampleMemberId. Uno a mano puede traer fields, que nacen sin valores, y presentation (E13). Devuelve el detalle y el mapa de ids de las opciones nuevas.";
        if (path.EndsWith("/filter-counts", StringComparison.Ordinal)) return "Solo {all, active}: lo que dice el resumen del listado (262).";
        if (path.EndsWith("/items", StringComparison.Ordinal)) return "Opciones por posición, paginadas, con search y status (active, inactive o all), y ids repetido (hasta 100 y sin vacíos) para nombrar las opciones de una fuente. Cada opción trae fields (el valor canónico de cada campo por su id: número como texto, fecha yyyy-MM-dd, sí/no booleano y una fuente con el id de su opción) y presentationIssue (E13).";
        if (path.EndsWith("/deletion", StringComparison.Ordinal))
            return method == HttpMethod.Delete
                ? "Solo en Development. Revalida la versión y el uso bajo bloqueo. Elimina la lista y sus opciones con auditoría. Si está bloqueada, el 409 incluye reason con el motivo de la vista previa."
                : "Devuelve la versión, el total de opciones propias incluidas las inactivas y el motivo de bloqueo. Solo en Development puede autorizarse una lista sin uso con continuidad desde el alta.";
        if (path.EndsWith("/used-by", StringComparison.Ordinal)) return "Formularios que usan el catálogo (E14, §5), paginados, con search y sort por name (con - delante el otro sentido). Pide forms.read, porque devuelve nombres de formularios.";
        if (path.EndsWith("/imports/previews", StringComparison.Ordinal)) return "Revisa el archivo o lo pegado (mode append al pegar, replace con un archivo) sin escribir: versión leída, SHA-256 y las cuatro listas paginadas con el page y el pageSize del pedido. Una columna por campo activo, por su nombre o su clave, con sus errores por fila y columna (Forms.Catalog.FieldValueInvalid, FieldValueRequired y FieldValueDuplicate, E13). De a una por persona (Busy) y con lugar en la organización y la instalación (429 TooManyAtOnce, con Retry-After).";
        if (path.EndsWith("/imports", StringComparison.Ordinal)) return "Aplica lo revisado en una UoW: el mismo archivo (409 FileChanged si el SHA-256 difiere), la versión de la revisión, skipErrorRows y confirmedDeactivations con la cantidad exacta. Más del 25 % de bajas o del 10 % de filas con error sin confirmar es 400 ConfirmationRequired.";
        if (path.EndsWith("/export", StringComparison.Ordinal)) return "XLSX con todas las opciones, activas y dadas de baja, con las columnas de la plantilla (C10) y una por campo activo, como en pantalla (119). De a una por persona.";
        if (path.EndsWith("/template", StringComparison.Ordinal)) return "XLSX de la plantilla para el valueType pedido, sin barrera (C11); con catalogId, también las columnas de los campos activos de ese catálogo (E13), y uno ajeno o que no existe es 404.";
        if (path.EndsWith("/sources/members", StringComparison.Ordinal)) return "La fuente «Miembros»: su versión y el catálogo cerrado de columnas y operadores (§4).";
        if (path.Contains("/sources/", StringComparison.Ordinal)) return "Lista paginada con search y orden por name, para editar los filtros.";
        if (path.EndsWith("/sample-members", StringComparison.Ordinal)) return "Personas de ejemplo de la organización, sin correo, con los nombres de sus empresas y sus roles (vacíos sin users.read, KAN-159). Con ids repetido (hasta 100), solo lista esas personas.";
        if (path.EndsWith("/sample-contacts", StringComparison.Ordinal)) return "Clientes de ejemplo de Clientes, sin teléfono (C12). Con ids repetido (hasta 100), solo lista esos clientes. Sin whatsapp.customers, devuelve página vacía y restrictedReason en lugar de 403 (KAN-158).";
        if (offerPreview) return "«Como si lo recibiera» de una pregunta con filtros por destinatario sin guardar (E16): el estado (Ready, RecipientDataMissing con missingData o FilterUnavailable), el total exacto y hasta 20 opciones con la presentación de la pregunta. No escribe ni toma bloqueos.";
        if (path.EndsWith("/offer-maximums", StringComparison.Ordinal)) return "El máximo por persona con los filtros sin guardar (E16, precisión 7): max, maxLabel (los valores de la combinación más grande, null con solo filtros fijos), limit y peopleWithoutData, cuántas personas activas con formrecords.create no tienen cada dato, sin nombres. No escribe ni toma bloqueos.";
        if (path.EndsWith("/previews", StringComparison.Ordinal)) return "Vista previa de unos filtros sin guardar con la persona o el cliente de ejemplo como destinatario; no escribe. Hasta 200 opciones, total exacto y exceedsLimit; sin permiso sobre la fuente (whatsapp.customers para Contacts; users.read o formcatalogs.manage para Members), devuelve lista vacía y restrictedReason en lugar de 403 (KAN-158, KAN-159).";
        return method == HttpMethod.Get
            ? "Detalle con los nombres de los roles y las empresas del filtro, la persona o el cliente de ejemplo, canManage, itemCounts y quién lo guardó por última vez. Desde la E13, fields (los campos en su orden, también los quitados, con valuesCount y, desde la E16, role: Data o Filter, ausente es Data), presentation y presentationIssues ({count, examples}, hasta tres)."
            : "Guarda todo junto con su versión (C3): items solo con lo nuevo o cambiado (con el delta de sus fields: ausente conserva y null limpia), moves, sort o deleteItems (hasta 500), que no se combinan entre sí. sort.column es Text, Code o el id de un campo activo guardado. fields es la lista entera de los campos activos si cambió, con id o localId y su role (Data o Filter, E16; sin él, Data); confirmedFieldRemovals, los campos con valores que se quitan; presentation, qué va en WhatsApp (E13). Un campo que usa un filtro no se quita ni cambia de papel, tipo o fuente (FieldInUse con filters en uses); una opción que nombra un filtro fijo o que tiene una persona en sus datos no se borra (ItemInUse con forms o people en uses), y un catálogo fuente de un dato activo de las personas no se da de baja (SourceInUse) (E16). Devuelve la versión y los mapas de ids de las opciones y de los campos nuevos.";
    }

    /// <summary>
    /// Los campos de las opciones (E13): el valor de cada campo va por la identidad del campo, como texto (un número o una fecha
    /// <c>yyyy-MM-dd</c> o la identidad de una opción fuente) o como booleano; en el delta de una opción, <c>null</c> lo limpia.
    /// </summary>
    private static void DescribeFields(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (Property(schemas, "FormCatalogItemRow", "fields") is { } saved)
            saved.AdditionalProperties = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Boolean };
        if (Property(schemas, "FormCatalogItemHttpInput", "fields") is { } delta)
        {
            // Lo lee NormalizedJsonValuesJsonConverter, que limpia sus textos: el tipo se dice acá y no depende del conversor.
            delta.Type = JsonSchemaType.Object | JsonSchemaType.Null;
            delta.AdditionalProperties = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Boolean | JsonSchemaType.Null };
            delta.MaxProperties = FormCatalogLimits.MaxStoredFields;
        }
        if (Property(schemas, "FormCatalogFieldHttpInput", "key") is { } key) key.Pattern = FieldKeyPattern;
        if (Property(schemas, "FormCatalogFieldHttpInput", "maxLength") is { } length)
        {
            length.Minimum = "1";
            length.Maximum = VersionWireFormatter.Format(FormsTextLimits.FieldTextLength);
        }
    }

    private static OpenApiSchema? Property(IDictionary<string, IOpenApiSchema> schemas, string schema, string property) =>
        schemas.TryGetValue(schema, out var value) && value is OpenApiSchema found && found.Properties?.TryGetValue(property, out var member) == true
            ? member as OpenApiSchema : null;
}
