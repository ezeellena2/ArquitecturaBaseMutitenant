using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed partial class FormsContractContributor
{
    private const string PlatformLibraryPrefix = "/api/platform/forms";
    private const string TemplatePath = "/templates/{id}";
    private const string CategoryPath = "/template-categories/{id}";

    private static bool IsLibraryPath(string relative) => relative is "/templates" or "/template-categories"
        || relative.StartsWith("/templates/", StringComparison.Ordinal)
        || relative.StartsWith("/template-categories/", StringComparison.Ordinal);

    private static void DescribeLibraryOperations(OpenApiDocument document)
    {
        foreach (var (path, item) in document.Paths)
        {
            var platform = path.StartsWith(PlatformLibraryPrefix + "/", StringComparison.Ordinal);
            var scope = platform ? PlatformLibraryPrefix : FormsPrefix;
            if (!path.StartsWith(scope + "/", StringComparison.Ordinal)) continue;

            var relative = path[scope.Length..];
            if (!IsLibraryPath(relative)) continue;
            foreach (var (method, operation) in item.Operations ?? [])
            {
                var idempotent = method == HttpMethod.Post &&
                    relative is "/templates" or "/template-categories" or TemplatePath + "/use";
                HttpContractDocumentation.Describe(document, path, method, LibraryDescription(relative, method, platform),
                    LibraryErrors(relative, method, idempotent, operation), idempotent, authenticated: true,
                    examples: FormLibraryContractExamples.Request(relative, method));
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create(platform ? "platform" : "business")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(new JsonArray(JsonValue.Create(
                    platform ? PlatformPermissions.Forms.ManageTemplates : Permissions.Forms.Manage)));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create(
                    platform ? "installed-management" : "feature:forms")!);
                if (idempotent)
                    operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create(
                        relative == TemplatePath + "/use" ? nameof(IdempotencyMode.DurableReference) : nameof(IdempotencyMode.BufferedJson))!);
                DescribeLibraryQuery(operation);
                FormLibraryContractExamples.Response(relative, method, platform, operation);
            }
        }

        DescribeFolderOperations(document);
    }

    private static string LibraryDescription(string relative, HttpMethod method, bool platform) => relative switch
    {
        "/templates" when method == HttpMethod.Post => "Crea un borrador de plantilla en la categoría indicada.",
        "/templates" when platform => "Plantillas con paginado, búsqueda, estado y categoría. Ordena por nombre, categoría, estado, cantidad de organizaciones que la usaron o última publicación, con lo vacío al final.",
        "/templates" => "Solo plantillas publicadas. Si la organización tiene copias vigentes, incluye la última y cuántas tiene.",
        "/templates/filter-counts" => "Resumen de cantidades por estado para la búsqueda y la categoría solicitadas.",
        TemplatePath when platform => "Borrador, publicación, retiro y cantidad de organizaciones que la usaron.",
        TemplatePath => "Última versión publicada, con preguntas, catálogos y reglas de ejemplo del paquete.",
        TemplatePath + "/versions" => "Historial de publicaciones por fecha e Id descendentes, con cursor opaco y sin total.",
        TemplatePath + "/draft" => "Guarda el paquete del editor usando la versión esperada.",
        TemplatePath + "/publication-checks" => "Comprueba cómo está el borrador sin guardarlo y muestra los problemas y cambios. Pide la misma prueba reciente de Plataforma que la acción de publicar.",
        TemplatePath + "/publish" => "Comprueba y publica. Una retirada que no cambió vuelve a publicar la misma versión.",
        TemplatePath + "/retire" => "Retira la plantilla de la biblioteca sin cambiar las copias ya creadas.",
        TemplatePath + "/use-proposal" => "Ofrece un prefijo libre en esta organización.",
        TemplatePath + "/use" => "Crea el borrador en esta organización desde la versión publicada. Si trae catálogos pide además formcatalogs.manage.",
        "/template-categories" when method == HttpMethod.Post => "Crea una categoría al final del orden actual.",
        "/template-categories" when platform => "Categorías editables paginadas por posición e Id.",
        "/template-categories" => "Categorías con alguna plantilla publicada paginadas por posición e Id.",
        CategoryPath when method == HttpMethod.Delete => "Borra una categoría que no tenga plantillas.",
        CategoryPath => "Cambia el nombre de la categoría.",
        CategoryPath + "/move" => "Intercambia la posición con la categoría de arriba o abajo.",
        _ => string.Empty,
    };

    private static List<HttpContractError> LibraryErrors(string relative, HttpMethod method, bool idempotent, OpenApiOperation operation)
    {
        var errors = FormOperationErrors();
        void Add(int status, Error error, string? field = null) => errors.Add(FormTextError(status, error.Code, field));
        if (operation.Responses?.ContainsKey("501") == true)
            errors.Add(HttpContractDocumentation.CoreError(501, ContractErrors.NotImplementedCode));
        if (operation.Responses?.ContainsKey("400") == true)
            errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        if (idempotent) AddIdempotencyErrors(errors);
        if (!idempotent && operation.Responses?.ContainsKey("409") == true)
            errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
        if (relative.StartsWith(TemplatePath, StringComparison.Ordinal))
            Add(404, FormTemplateErrors.NotFound);
        if (relative.StartsWith(CategoryPath, StringComparison.Ordinal) ||
            relative == "/templates" && method == HttpMethod.Post || relative == TemplatePath + "/draft")
            Add(404, FormTemplateCategoryErrors.NotFound);
        if (relative is TemplatePath + "/publish" or TemplatePath + "/retire" ||
            relative.StartsWith("/template-categories", StringComparison.Ordinal) && method != HttpMethod.Get)
            Add(400, FormTemplateErrors.ReasonRequired, "reason");

        if (relative == TemplatePath + "/draft")
            Add(400, FormTemplateErrors.Invalid, "draft");
        if (relative == TemplatePath + "/publish")
        {
            Add(400, FormTemplateErrors.Incomplete, "name");
            Add(400, FormTemplateErrors.Invalid, "questions[0]");
            Add(400, FormTemplateErrors.ChannelIssues);
            Add(409, FormTemplateErrors.NothingToPublish);
        }
        if (relative == TemplatePath + "/retire")
            Add(409, FormTemplateErrors.NotPublished);
        if (relative == CategoryPath + "/move")
            Add(409, FormTemplateCategoryErrors.MoveOutOfRange);
        if (relative == CategoryPath && method == HttpMethod.Delete)
            Add(409, FormTemplateCategoryErrors.InUse);
        if (relative == TemplatePath + "/use")
        {
            Add(400, FormDefinitionErrors.PrefixInvalid, "prefix");
            Add(404, FormDefinitionErrors.NotFound);
            Add(409, FormDefinitionErrors.PrefixTaken, "prefix");
            AddTemplateCopyErrors(errors);
        }
        return errors;
    }

    /// <summary>Lo que frena una copia, se pida desde la biblioteca o desde un documento: los catálogos que trae y la carpeta donde queda.</summary>
    private static void AddTemplateCopyErrors(List<HttpContractError> errors) => errors.AddRange([
        FormTextError(403, FormTemplateErrors.CatalogPermissionRequired.Code),
        FormTextError(404, FormFolderErrors.NotFoundCode),
        FormTextError(409, FormFolderErrors.LimitReachedCode),
        FormTextError(409, FormFolderErrors.NameTakenCode, "folderId"),
        FormTextError(409, FormFolderErrors.SystemDestinationRequiredCode, "folderId"),
    ]);

    private static void DescribeLibraryQuery(OpenApiOperation operation)
    {
        DescribeStandardPageQuery(operation);
        DescribeEntryQuery(operation, "state", LogicEnum("all", "draft", "published", "retired"));
        DescribeEntryQuery(operation, "sort", LogicEnum("name", "-name", "category", "-category", "state", "-state", "usedByCount",
            "-usedByCount", "lastPublishedAtUtc", "-lastPublishedAtUtc"));
        DescribeEntryQuery(operation, "limit", new OpenApiSchema
        {
            Type = JsonSchemaType.Integer,
            Minimum = "1",
            Maximum = "100",
            Default = JsonValue.Create(CursorRequest.DefaultLimit),
        });
    }

    private static void DescribeLibrarySchemas(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        if (LogicSchema(schemas, nameof(FormTemplateQuestion))?.Properties is { } question)
        {
            var visibility = LogicArray(new OpenApiSchemaReference(LogicConditionName, document), FormDraftLogic.MaxConditions);
            visibility.Type = JsonSchemaType.Array | JsonSchemaType.Null;
            question["visibleIf"] = visibility;
            question["calculation"] = OptionalLogicSchema(CalculationName, document);
            question["rows"] = OptionalLogicSchema(RowsRangeName, document);
        }
        foreach (var name in new[] { nameof(FormTemplateDraft), nameof(FormLibraryDetailResponse) })
        {
            SetBound(name, "questions", FormDraft.MaxQuestions + 1);
            SetBound(name, "titles", FormDraft.MaxTitles);
            SetBound(name, "catalogs", FormTemplateLimits.Catalogs);
            SetBound(name, "rules", FormRuleSet.MaxRules);
            SetLength(name, "description", FormTemplateLimits.Description);
        }
        SetBound(nameof(FormRulesResponse), "suggestedRules", FormRuleSet.MaxRules);
        SetBound(nameof(FormTemplateQuestion), "options", FormLimits.MaxQuestionOptions);
        SetBound(nameof(FormTemplateQuestion), "recipientFilters", FormRecipientFilterLimits.MaxFilters);
        SetBound(nameof(FormTemplateCatalog), "fields", FormCatalogLimits.MaxFields);
        SetBound(nameof(FormTemplateCatalog), "items", FormTemplateLimits.ManualItems);
        SetBound(nameof(FormTemplateCatalogPresentation), "title", FormCatalogLimits.MaxPresentationPlaces);
        SetBound(nameof(FormTemplateCatalogPresentation), "description", FormCatalogLimits.MaxPresentationPlaces);
        SetBound(nameof(FormTemplateRule), "conditions", FormRuleSet.MaxSteps);
        SetBound(nameof(FormTemplateRule), "actions", FormRuleSet.MaxSteps);
        SetBound(nameof(FormTemplateRuleCondition), "values", FormRecordCondition.MaxValues);
        SetBound(nameof(FormTemplatePdfDesign), "sections", FormDraft.MaxTitles);
        SetBound(nameof(FormTemplatePdfDesign), "signatures", 3);
        SetBound(nameof(FormPdfSection), "fieldIds", FormDraft.MaxQuestions + 1);
        SetBound(nameof(FormTemplatePublicationCheckResponse), "issues", FormLimits.MaxPublicationIssues);
        SetBound(nameof(FormTemplatePublicationCheckResponse), "changes", FormTemplateLimits.Changes);
        SetLength(nameof(FormLibraryItemResponse), "description", FormTemplateLimits.Description);
        SetLength(nameof(FormTemplateDraft), "name", FormsTextLimits.FormName);
        SetLength(nameof(FormTemplateDraft), "suggestedPrefix", FormsTextLimits.FormPrefix);
        SetLength(nameof(FormTemplateDraft), "submitLabel", FormsTextLimits.SubmitLabel);
        SetLength(nameof(FormDraftChoice), "label", FormsTextLimits.ChoiceLabel);
        SetLength(nameof(FormDraftTitle), "text", FormsTextLimits.SectionTitle);
        SetLength(nameof(FormTemplateQuestion), "label", FormsTextLimits.QuestionLabel);
        SetLength(nameof(FormTemplateQuestion), "help", FormsTextLimits.QuestionHelp);
        SetLength(nameof(FormTemplateCatalogItem), "code", FormsTextLimits.OptionCode);
        SetLength(nameof(FormTemplateCatalogItem), "text", FormsTextLimits.OptionText);
        SetLength(nameof(FormTemplateCatalogItem), "detail", FormsTextLimits.OptionDetail);
        if (Property(schemas, nameof(FormTemplateCatalogItem), "fields") is { } values)
        {
            values.MaxProperties = FormCatalogLimits.MaxStoredFields;
            values.AdditionalProperties = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Boolean | JsonSchemaType.Null };
            values.Description = "Valores por UUID de campo: texto canónico, verdadero o falso. Una referencia a una opción de otro catálogo guarda su código local.";
        }
        SetLength(nameof(CreateFormTemplateCategoryHttpRequest), "name", FormTemplateLimits.CategoryName);
        SetLength(nameof(UpdateFormTemplateCategoryHttpRequest), "name", FormTemplateLimits.CategoryName);
        foreach (var request in new[] { nameof(PublishFormTemplateHttpRequest), nameof(RetireFormTemplateHttpRequest),
            nameof(CreateFormTemplateCategoryHttpRequest), nameof(UpdateFormTemplateCategoryHttpRequest),
            nameof(MoveFormTemplateCategoryHttpRequest), nameof(DeleteFormTemplateCategoryHttpRequest) })
            SetLength(request, "reason", ReasonLength);

        void SetBound(string name, string member, int count)
        {
            if (Property(schemas, name, member) is not { } property) return;
            property.MaxItems = count;
            foreach (var alternative in property.OneOf?.OfType<OpenApiSchema>() ?? [])
                if (alternative.Type == JsonSchemaType.Array) alternative.MaxItems = count;
        }
        void SetLength(string name, string member, int count)
        {
            if (Property(schemas, name, member) is { } property) property.MaxLength = count;
        }
    }

    private static OpenApiSchema OptionalLogicSchema(string name, OpenApiDocument document) => new()
    {
        OneOf = [new OpenApiSchema { Type = JsonSchemaType.Null }, new OpenApiSchemaReference(name, document)],
    };
}
