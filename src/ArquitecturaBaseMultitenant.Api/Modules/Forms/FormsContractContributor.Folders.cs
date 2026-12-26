using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.OpenApi;
using FormsPermissions = ArquitecturaBaseMultitenant.Domain.Authorization.Permissions.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

/// <summary>
/// La parte de carpetas del contrato (E26): topes, largos, permisos alternativos y errores de cada ruta, que no salen solos del código.
/// </summary>
internal sealed partial class FormsContractContributor
{
    private const string FoldersPrefix = FormsPrefix + "/folders";
    private const string FormFoldersAssignPath = FormsPrefix + "/{id}/folders";
    private const string CatalogFoldersAssignPath = Prefix + "/{id}/folders";

    private static readonly (string Schema, string Property, int MaxItems)[] FolderBounds =
    [
        (nameof(FormFolderMenuResponse), "folders", FormFolderLimits.MaxFoldersPerOrganization),
        (nameof(FormFolderPanelResponse), "forms", FormFolderLimits.MaxMenuFormsPerFolder),
        (nameof(FormFolderPanelResponse), "subfolders", FormFolderLimits.MaxSubfoldersPerRoot),
        (nameof(FormFolderPanelSubfolderItem), "forms", FormFolderLimits.MaxMenuFormsPerFolder),
        (nameof(CreateFormFolderHttpRequest), "formIds", FormFolderLimits.MaxBatchFormIds),
        (nameof(UpdateFormFolderFormsHttpRequest), "addFormIds", FormFolderLimits.MaxBatchFormIds),
        (nameof(UpdateFormFolderFormsHttpRequest), "removeFormIds", FormFolderLimits.MaxBatchFormIds),
        (nameof(UpdateAssignedFoldersHttpRequest), "folderIds", FormFolderLimits.MaxFoldersPerOrganization),
        (nameof(FormAssignedFoldersResponse), "folderIds", FormFolderLimits.MaxFoldersPerOrganization),
        (nameof(FormSummaryResponse), "folders", FormFolderLimits.MaxRowFolderBadges),
        (nameof(FormOverviewResponse), "folders", FormFolderLimits.MaxRowFolderBadges),
        (nameof(FormEntryListItemResponse), "folders", FormFolderLimits.MaxRowFolderBadges),
        (nameof(PendingFormApprovalsResponse), "folders", FormFolderLimits.MaxRowFolderBadges),
        (nameof(FormCatalogRow), "folders", FormFolderLimits.MaxRowFolderBadges),
    ];

    private static readonly (string Schema, string Property, int MaxLength)[] FolderLengths =
    [
        (nameof(CreateFormFolderHttpRequest), "name", FormsTextLimits.FolderName),
        (nameof(CreateFormFolderHttpRequest), "icon", FormsTextLimits.FolderIcon),
        (nameof(UpdateFormFolderHttpRequest), "name", FormsTextLimits.FolderName),
        (nameof(UpdateFormFolderHttpRequest), "icon", FormsTextLimits.FolderIcon),
        (nameof(MoveFormFolderHttpRequest), "icon", FormsTextLimits.FolderIcon),
        (nameof(FormTemplateDraft), "systemFolderKey", FormsTextLimits.FolderSystemKey),
    ];

    private static bool IsFolderPath(string path) =>
        path == FoldersPrefix
        || path.StartsWith(FoldersPrefix + "/", StringComparison.Ordinal)
        || path == FormFoldersAssignPath
        || path == CatalogFoldersAssignPath;

    private static void DescribeFolderSchemas(IDictionary<string, IOpenApiSchema> schemas)
    {
        foreach (var (schema, property, maxItems) in FolderBounds)
            if (Property(schemas, schema, property) is { } value) value.MaxItems = maxItems;
        foreach (var (schema, property, maxLength) in FolderLengths)
            if (Property(schemas, schema, property) is { } value) value.MaxLength = maxLength;
    }

    private static void DescribeFolderOperations(OpenApiDocument document)
    {
        foreach (var (path, item) in document.Paths.Where(pair => IsFolderPath(pair.Key)))
            foreach (var (method, operation) in item.Operations ?? [])
            {
                var idempotent = path == FoldersPrefix && method == HttpMethod.Post;
                HttpContractDocumentation.Describe(document, path, method,
                    "Carpetas de formularios y catálogos en dos niveles (E26). " + FolderDescription(path, method),
                    FolderErrors(path, method, idempotent), idempotent: idempotent, authenticated: true);
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create("business")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(FolderPermissionsNode(path));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create("feature:forms")!);
                if (idempotent) operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create("BufferedJson")!);
                if (path is FoldersPrefix + "/options" or FoldersPrefix + "/{id}/forms")
                {
                    DescribeStandardPageQuery(operation);
                    if (path == FoldersPrefix + "/options")
                        DescribeEntryQuery(operation, "scope", LogicEnum("forms", "catalogs"));
                }
                // El filtro ids de las opciones, repetido: para nombrar las ya elegidas que no están en la página.
                foreach (var parameter in operation.Parameters ?? [])
                    if (parameter.Name == "Ids" && parameter.Schema is OpenApiSchema ids) ids.MaxItems = FormFolderLimits.MaxOptionIds;
                foreach (var response in operation.Responses?.Values.AsEnumerable() ?? [])
                    if (response.Content?.ContainsKey("application/json") == true)
                    { response.Content.Remove("text/plain"); response.Content.Remove("text/json"); }
            }

        foreach (var listPath in new[] { FormsPrefix, FormsPrefix + "/overview", EntryListPath, FormsPrefix + "/pending", Prefix })
        {
            if (document.Paths.TryGetValue(listPath, out var item)
                && item.Operations?.TryGetValue(HttpMethod.Get, out var getOp) == true)
            {
                DescribeEntryQuery(getOp, "folderId", LogicFieldId("Carpeta; si es raíz incluye sus subcarpetas."));
                DescribeEntryQuery(getOp, "withoutFolder", EntryBoolean("Solo elementos sin carpeta asignada."));
            }

            HttpContractDocumentation.AddErrors(document, listPath, HttpMethod.Get,
                [FormTextError(400, FormFolderErrors.InvalidFilterCode, "folderId")]);
        }
    }

    private static JsonArray FolderPermissionsNode(string path)
    {
        string[] list = path switch
        {
            FoldersPrefix + "/menu" or FoldersPrefix + "/{id}/panel" =>
                [FormsPermissions.Manage, FormsPermissions.Read, FormsPermissions.RecordsRead, FormsPermissions.RecordsCreate, FormsPermissions.ApprovalsDecide],
            FoldersPrefix + "/options" =>
                [FormsPermissions.Manage, FormsPermissions.Read, FormsPermissions.RecordsRead, FormsPermissions.RecordsCreate, FormsPermissions.ApprovalsDecide, FormsPermissions.CatalogsRead, FormsPermissions.CatalogsManage],
            CatalogFoldersAssignPath => [FormsPermissions.CatalogsManage],
            _ => [FormsPermissions.Manage],
        };
        return new JsonArray([.. list.Select(permission => (JsonNode)JsonValue.Create(permission)!)]);
    }

    private static string FolderDescription(string path, HttpMethod method) => path switch
    {
        FoldersPrefix + "/menu" => "Carpetas raíz visibles en el riel lateral según permisos efectivos (CM5).",
        FoldersPrefix + "/{id}/panel" => "Panel de una carpeta raíz con sus formularios activos publicados, subcarpetas y destino de apertura por permiso.",
        FoldersPrefix + "/options" => "Selector paginado para filtros y asignación. Nunca expone nombres ni cantidades de formularios.",
        FoldersPrefix when method == HttpMethod.Post => "Crea una carpeta raíz o subcarpeta con emoji único opcional (📁 por defecto) y formularios iniciales.",
        FoldersPrefix + "/{id}" when method == HttpMethod.Get => "Detalle administrativo con recuentos del subárbol para editar, mover o confirmar borrado.",
        FoldersPrefix + "/{id}" when method == HttpMethod.Put => "Cambia nombre y/o emoji con control de concurrencia optimista.",
        FoldersPrefix + "/{id}" when method == HttpMethod.Delete => "Borra la carpeta (y sus subcarpetas si es raíz) y sus vínculos, conservando formularios y catálogos.",
        FoldersPrefix + "/{id}/parent" => "Mueve la carpeta al primer nivel o dentro de otra carpeta raíz. Bloquea ciclos, tercer nivel y carpetas del sistema.",
        FoldersPrefix + "/{id}/forms" when method == HttpMethod.Get => "Formularios asignables de la organización con búsqueda y paginado.",
        FoldersPrefix + "/{id}/forms" when method == HttpMethod.Put => "Agrega o quita formularios en la carpeta con versión optimista.",
        FormFoldersAssignPath when method == HttpMethod.Get => "Carpetas asignadas al formulario y su token de revisión determinístico.",
        FormFoldersAssignPath => "Reemplaza las carpetas asignadas al formulario validando la revisión.",
        CatalogFoldersAssignPath when method == HttpMethod.Get => "Carpetas asignadas al catálogo y su token de revisión determinístico.",
        CatalogFoldersAssignPath => "Reemplaza las carpetas asignadas al catálogo validando la revisión, sin afectar la evidencia de uso 320.",
        _ => string.Empty,
    };

    private static List<HttpContractError> FolderErrors(string path, HttpMethod method, bool idempotent)
    {
        var errors = FormOperationErrors();
        if (method != HttpMethod.Get || path is FoldersPrefix + "/options" or FoldersPrefix + "/{id}/forms")
            errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        if (idempotent) AddIdempotencyErrors(errors);

        AddFolderNotFoundErrors(path, method, errors);
        AddFolderWriteErrors(path, method, errors);
        return errors;
    }

    private static void AddFolderNotFoundErrors(string path, HttpMethod method, List<HttpContractError> errors)
    {
        if (path != FoldersPrefix + "/menu" && path != FoldersPrefix + "/options"
            && !(method == HttpMethod.Get && path is FormFoldersAssignPath or CatalogFoldersAssignPath))
            errors.Add(FormTextError(404, FormFolderErrors.NotFoundCode));
        if (path == FormFoldersAssignPath || (method != HttpMethod.Get && path is FoldersPrefix or FoldersPrefix + "/{id}/forms"))
            errors.Add(FormTextError(404, FormDefinitionErrors.NotFoundCode));
        if (path == CatalogFoldersAssignPath)
            errors.Add(FormTextError(404, FormCatalogErrors.NotFoundCode));
    }

    private static void AddFolderWriteErrors(string path, HttpMethod method, List<HttpContractError> errors)
    {
        if (method == HttpMethod.Get) return;
        if (path is FoldersPrefix or FoldersPrefix + "/{id}" or FoldersPrefix + "/{id}/parent" && method != HttpMethod.Delete)
            errors.Add(FormTextError(400, FormFolderErrors.IconInvalidCode, "icon"));
        if (path == FoldersPrefix && method == HttpMethod.Post)
        {
            errors.AddRange([FormTextError(409, FormFolderErrors.NameTakenCode, "name"),
                FormTextError(409, FormFolderErrors.LimitReachedCode),
                FormTextError(409, FormFolderErrors.MaxDepthExceededCode, "parentFolderId")]);
            return;
        }

        var conflictField = path is FormFoldersAssignPath or CatalogFoldersAssignPath ? "revision" : "version";
        errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", conflictField));
        if (path == FoldersPrefix + "/{id}" && method == HttpMethod.Put)
            errors.Add(FormTextError(409, FormFolderErrors.NameTakenCode, "name"));
        else if (path == FoldersPrefix + "/{id}/parent")
            errors.AddRange([FormTextError(409, FormFolderErrors.NameTakenCode, "name"),
                FormTextError(409, FormFolderErrors.MaxDepthExceededCode, "parentFolderId"),
                FormTextError(409, FormFolderErrors.HasSubfoldersCode),
                FormTextError(409, FormFolderErrors.CannotMoveIntoSelfCode, "parentFolderId"),
                FormTextError(409, FormFolderErrors.SystemProtectedCode)]);
        else if (path == FoldersPrefix + "/{id}" && method == HttpMethod.Delete)
            errors.Add(FormTextError(409, FormFolderErrors.SystemProtectedCode));
    }
}
