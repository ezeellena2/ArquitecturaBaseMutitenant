using System.Globalization;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.OpenApi;
using FormsPermissions = ArquitecturaBaseMultitenant.Domain.Authorization.Permissions.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed partial class FormsContractContributor
{
    private const string FormsPrefix = "/api/organization/forms";
    private const string PrefixPattern = "^[A-Z][A-Z0-9]{0,11}$";

    private static readonly string[] WhatsAppFormSendPaths =
    [
        "/api/organization/whatsapp/customers/conversations/{id}/forms",
        "/api/organization/whatsapp/internal/conversations/{id}/forms",
    ];

    private static void DescribeFormSchemas(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (Property(schemas, "CreateFormHttpRequest", "prefix") is { } createPrefix) createPrefix.Pattern = PrefixPattern;
        if (Property(schemas, "UpdateFormDraftHttpRequest", "prefix") is { } updatePrefix) updatePrefix.Pattern = PrefixPattern;
    }

    private static void DescribeFormsProblemProperties(OpenApiDocument document, IDictionary<string, IOpenApiSchema> properties)
    {
        properties[FormPublicationErrors.PublicationIdKey] = new OpenApiSchema
        {
            Type = JsonSchemaType.String | JsonSchemaType.Null,
            Format = "uuid",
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
        foreach (var (path, item) in document.Paths.Where(pair => IsFormDefinitionPath(pair.Key)))
            foreach (var (method, operation) in item.Operations ?? [])
            {
                var idempotent = IsFormsIdempotent(path, method);
                HttpContractDocumentation.Describe(document, path, method,
                    "Formularios de la organización (E14). La organización sale del token; un formulario ajeno o con forms apagada es 404. "
                    + "Responde 501 General.Contract.NotImplemented hasta que su tarea conecte la ruta con su servicio. "
                    + FormDescription(path, method),
                    FormErrors(path, method), idempotent: idempotent, authenticated: true);
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create("business")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(new JsonArray(JsonValue.Create(FormPermission(path, method))));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create("feature:forms")!);
                if (idempotent) operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create("BufferedJson")!);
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
        };
        foreach (var sendPath in WhatsAppFormSendPaths)
            HttpContractDocumentation.AddErrors(document, sendPath, HttpMethod.Post, offerErrors);
    }

    private static bool IsFormDefinitionPath(string path) =>
        path == FormsPrefix || path.StartsWith(FormsPrefix + "/", StringComparison.Ordinal)
            && !path.StartsWith(Prefix, StringComparison.Ordinal);

    /// <summary>Solo los POST con 201 o 202 llevan Idempotency-Key; publication-checks, check, resolution y discard responden 200 y no la llevan.</summary>
    private static bool IsFormsIdempotent(string path, HttpMethod method) =>
        method == HttpMethod.Post && (path == FormsPrefix || path.EndsWith("/publications", StringComparison.Ordinal));

    private static string FormPermission(string path, HttpMethod method) =>
        path == FormsPrefix && method == HttpMethod.Post || path.EndsWith("/draft", StringComparison.Ordinal)
            ? FormsPermissions.Manage
            : path.EndsWith("/publication-checks", StringComparison.Ordinal)
                || path.EndsWith("/publications", StringComparison.Ordinal) && method == HttpMethod.Post
                || path.EndsWith("/check", StringComparison.Ordinal)
                || path.EndsWith("/resolution", StringComparison.Ordinal)
                || path.EndsWith("/discard", StringComparison.Ordinal)
                ? FormsPermissions.Publish
                : FormsPermissions.Read;

    private static List<HttpContractError> FormErrors(string path, HttpMethod method)
    {
        var errors = new List<HttpContractError>
        {
            HttpContractDocumentation.CoreError(401, "Http.Unauthorized"),
            HttpContractDocumentation.CoreError(403, "Http.Forbidden"),
            HttpContractDocumentation.CoreError(403, "Legal.AcceptanceRequired"),
            HttpContractDocumentation.CoreError(404, "Http.NotFound"),
            HttpContractDocumentation.CoreError(500, "General.Unexpected"),
            HttpContractDocumentation.CoreError(501, ContractErrors.NotImplementedCode),
        };
        void Add(int status, string code, string? field = null) => errors.Add(FormTextError(status, code, field));

        var list = path == FormsPrefix && method == HttpMethod.Get;
        var create = path == FormsPrefix && method == HttpMethod.Post;
        var updateDraft = path.EndsWith("/draft", StringComparison.Ordinal) && method == HttpMethod.Put;
        var checkPublication = path.EndsWith("/publication-checks", StringComparison.Ordinal);
        var createPublication = path.EndsWith("/publications", StringComparison.Ordinal) && method == HttpMethod.Post;
        var getPublication = path.EndsWith("/publications/{publicationId}", StringComparison.Ordinal) && method == HttpMethod.Get;
        var refreshPublication = path.EndsWith("/check", StringComparison.Ordinal);
        var resolvePublication = path.EndsWith("/resolution", StringComparison.Ordinal);
        var discardPublication = path.EndsWith("/discard", StringComparison.Ordinal);
        var preview = path.EndsWith("/preview", StringComparison.Ordinal);
        var withId = path.Contains("{id}", StringComparison.Ordinal);

        if (list || create || updateDraft || createPublication || resolvePublication)
            errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        if (IsFormsIdempotent(path, method))
            errors.AddRange([HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"),
                HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"), HttpContractDocumentation.CoreError(409, "Request.InProgress")]);
        if (updateDraft) errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
        if (withId) Add(404, FormDefinitionErrors.NotFoundCode);
        if (create || updateDraft)
        {
            errors.Add(HttpContractDocumentation.CoreError(413, ApiErrorCodes.InvalidRequest));
            Add(409, FormDefinitionErrors.PrefixTakenCode, "prefix");
            if (updateDraft) Add(409, FormDefinitionErrors.PrefixLockedCode, "prefix");
            Add(400, FormDefinitionErrors.PrefixInvalidCode, "prefix");
            Add(400, FormDraftErrors.QuestionInvalidCode, "questions.{i}");
            Add(400, FormDraftErrors.TooManyQuestionsCode, "questions");
            Add(400, FormDraftErrors.TooManyOptionsCode, "questions.{i}.options");
            Add(400, FormDraftErrors.CatalogUnavailableCode, "questions.{i}.catalogId");
        }
        if (createPublication)
        {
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
        }
        if (getPublication || refreshPublication || resolvePublication || discardPublication)
            Add(404, FormPublicationErrors.NotFoundCode);
        if (refreshPublication || preview)
            Add(429, FormPublicationErrors.MetaTooManyCallsCode);
        if (resolvePublication) Add(409, FormPublicationErrors.NotResolvableCode);
        if (discardPublication) Add(409, FormPublicationErrors.NotDiscardableCode);
        if (preview) Add(404, FormPublicationErrors.PreviewNotAvailableCode);
        return errors;
    }

    private static HttpContractError FormTextError(int status, string code, string? field = null) =>
        new(status, code, field,
            Resources.GetString(code, CultureInfo.GetCultureInfo("es")) ?? code,
            Resources.GetString(code, CultureInfo.GetCultureInfo("en")) ?? code);

    private static string FormDescription(string path, HttpMethod method)
    {
        if (path == FormsPrefix) return method == HttpMethod.Get
            ? "Listado paginado (10 por defecto; 20, 50 o 100) con search, status (all, published o drafts) y sort por name, questionCount, status o updatedAtUtc, con - delante el otro sentido (264)."
            : "Alta con el primer borrador y Location; sin prefix, el servidor propone uno libre a partir del nombre.";
        if (path.EndsWith("/filter-counts", StringComparison.Ordinal)) return "Solo {all}: el total que dice el resumen del listado (262).";
        if (path.EndsWith("/draft", StringComparison.Ordinal)) return "Guarda el borrador con concurrencia optimista (version) y devuelve la versión nueva y las identidades emitidas en el mismo orden.";
        if (path.EndsWith("/publication-checks", StringComparison.Ordinal)) return "Comprueba qué se publica en el diálogo sin escribir nada (T8 y T25): devuelve contentHash, canPublish, nextVersionNumber, issues y changes.";
        if (path.EndsWith("/publications", StringComparison.Ordinal)) return "Acepta la publicación (202) con el contentHash comprobado y Idempotency-Key; la misma clave devuelve la misma publicación («Repetir el mismo intento»).";
        if (path.EndsWith("/publications/{publicationId}", StringComparison.Ordinal)) return "Estado actual de una publicación en WhatsApp.";
        if (path.EndsWith("/check", StringComparison.Ordinal)) return "«Consultar publicación»: le pregunta el estado a Meta sin repetir un POST ni pedir Idempotency-Key.";
        if (path.EndsWith("/resolution", StringComparison.Ordinal)) return "«Salió» o «No salió» sobre una publicación en NeedsReview (175); lo protege el estado, sin version ni Idempotency-Key.";
        if (path.EndsWith("/discard", StringComparison.Ordinal)) return "«Descartar esta publicación» sobre una en Unconfirmed (225); lo protege el estado, sin version ni Idempotency-Key.";
        if (path.EndsWith("/preview", StringComparison.Ordinal)) return "Enlace interactivo temporal de la vista oficial de Meta (176), con Cache-Control: no-store.";
        return "Detalle del formulario con su borrador, su versión activa, la última publicación y los permisos de quien consulta.";
    }
}
