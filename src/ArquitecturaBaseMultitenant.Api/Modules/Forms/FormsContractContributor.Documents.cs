using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.OpenApi;
using FormsPermissions = ArquitecturaBaseMultitenant.Domain.Authorization.Permissions.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed partial class FormsContractContributor
{
    private const string DocumentsPath = FormsPrefix + "/documents";
    private const string DocumentSendersPath = DocumentsPath + "/options/senders";
    private const string DocumentPath = DocumentsPath + "/{id}";
    private const string DocumentRecordPath = DocumentPath + "/record";
    private const string FormAuthoringPath = FormsPrefix + "/assistant-proposals";
    private const string CatalogAuthoringPath = Prefix + "/assistant-proposals";
    private const string CatalogApprovalPath = Prefix + "/{id}/approval";
    private const string CatalogDiscardPath = Prefix + "/{id}";
    private const string ReadingStatsPath = FormPath + "/reading/stats";
    private const string ReadingExamplesPath = FormPath + "/reading/examples";

    private static void DescribeDocumentOperations(OpenApiDocument document)
    {
        if (document.Components?.Schemas is { } schemas)
        {
            SetBound(nameof(FormDocumentDetailResponse), "fields", FormDraft.MaxQuestions);
            SetBound(nameof(FormDocumentDetailResponse), "candidateForms", 100);
            SetBound(nameof(FormReadingStatsResponse), "precision", FormDraft.MaxQuestions);
            SetBound(nameof(FormReadingResponse), "fields", FormDraft.MaxQuestions);
            SetBound(nameof(FormReadingResponse), "duplicateFieldIds", FormDraft.MaxQuestions);
            SetBound(nameof(FormReadingFieldResponse), "validations", Enum.GetValues<FormFixedValidation>().Length);
            SetBound(nameof(FormReadingHttpInput), "fields", FormDraft.MaxQuestions);
            SetBound(nameof(FormReadingHttpInput), "duplicateFieldIds", FormDraft.MaxQuestions);
            SetBound(nameof(FormReadingFieldHttpInput), "validations", Enum.GetValues<FormFixedValidation>().Length);
            SetBound(nameof(FormAuthoringFormContent), "questions", FormDraft.MaxQuestions);
            SetBound(nameof(FormAuthoringFormContent), "titles", FormDraft.MaxQuestions);
            SetBound(nameof(FormAuthoringFormContent), "samples", FormDraft.MaxQuestions);
            SetBound(nameof(FormDocumentFacetsResponse), "states", Enum.GetValues<FormDocumentState>().Length);
            if (Property(schemas, nameof(FormDocumentSenderOptionsHttpRequest), "search") is { } search)
                search.MaxLength = PagedRequest.MaxSearchLength;
            if (Property(schemas, nameof(SaveFormDocumentHttpRequest), "values") is { } values &&
                Property(schemas, "FormEntryAnswer", "value") is { } answer)
            {
                values.AdditionalPropertiesAllowed = true;
                values.AdditionalProperties = answer;
                values.MaxProperties = FormDraft.MaxQuestions;
            }
            if (Property(schemas, "ProblemDetails", "code") is not null &&
                LogicSchema(schemas, "ProblemDetails")?.Properties is { } problemProperties)
                problemProperties["record"] = new OpenApiSchemaReference(nameof(FormDocumentRecordResponse), document);

            void SetBound(string schema, string property, int limit)
            {
                if (Property(schemas, schema, property) is { } value) value.MaxItems = limit;
            }
        }

        foreach (var (path, item) in document.Paths)
            foreach (var (method, operation) in item.Operations ?? [])
            {
                var permissions = DocumentPermissions(path, method);
                if (permissions.Length == 0) continue;
                var idempotent = path is DocumentRecordPath or DocumentPath + "/form-drafts" or FormAuthoringPath or CatalogAuthoringPath;
                var description = path.StartsWith(DocumentsPath, StringComparison.Ordinal)
                    ? "Documentos recibidos en la organización del token. Para revisar se comprueba el permiso de atender la bandeja del documento."
                    : "Lecturas y propuestas del Asistente en la organización del token.";
                HttpContractDocumentation.Describe(document, path, method, description,
                    DocumentErrors(path, method, idempotent, operation.Responses?.ContainsKey("501") == true),
                    idempotent: idempotent, authenticated: true);
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create("business")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(new JsonArray([.. permissions.Select(code => (JsonNode?)JsonValue.Create(code))]));
                var usesAssistant = path is DocumentPath + "/reading" or DocumentPath + "/form-proposal" or DocumentPath + "/form-drafts";
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create(usesAssistant ? "feature:forms+assistant" : "feature:forms")!);
                if (idempotent)
                    operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create(path == DocumentRecordPath ? "DurableReference" : "BufferedJson")!);
                if (path == DocumentRecordPath) DescribeDocumentRecordBody(document, operation);
                if (method == HttpMethod.Get && (path is DocumentPath or DocumentPath + "/content") || path == DocumentSendersPath)
                    DescribeDocumentReadHeaders(path, operation);
                DescribeDocumentExamples(path, method, operation);
                foreach (var response in operation.Responses?.Values.AsEnumerable() ?? [])
                    if (response.Content?.ContainsKey("application/json") == true)
                    {
                        response.Content.Remove("text/plain");
                        response.Content.Remove("text/json");
                    }
            }
    }

    private static string[] DocumentPermissions(string path, HttpMethod method) => path switch
    {
        DocumentPath + "/form-proposal" or DocumentPath + "/form-drafts" => [FormsPermissions.RecordsRead, FormsPermissions.Manage],
        DocumentsPath + "/search" or DocumentsPath + "/facets" or DocumentSendersPath or DocumentPath or DocumentPath + "/content" or DocumentPath + "/reading"
            or DocumentPath + "/discard" or DocumentPath + "/reopen" or DocumentRecordPath => [FormsPermissions.RecordsRead],
        FormAuthoringPath => [FormsPermissions.Read, FormsPermissions.Manage],
        CatalogAuthoringPath => [FormsPermissions.CatalogsRead, FormsPermissions.CatalogsManage],
        CatalogApprovalPath => [FormsPermissions.CatalogsManage],
        CatalogDiscardPath when method == HttpMethod.Delete => [FormsPermissions.CatalogsManage],
        ReadingStatsPath => [FormsPermissions.Read],
        ReadingExamplesPath => [FormsPermissions.Read, FormsPermissions.RecordsRead],
        _ => [],
    };

    private static List<HttpContractError> DocumentErrors(string path, HttpMethod method, bool idempotent, bool stub)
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

        if (stub) errors.Add(HttpContractDocumentation.CoreError(501, "General.Contract.NotImplemented"));
        if (path.StartsWith(DocumentPath, StringComparison.Ordinal)) Add(404, "Forms.Document.NotFound");
        if (path == DocumentPath && method == HttpMethod.Put || path is DocumentRecordPath or DocumentPath + "/reading" or DocumentPath + "/discard" or DocumentPath + "/reopen")
        {
            Add(403, "Forms.Document.InboxForbidden");
            errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
            Add(409, path == DocumentPath + "/reopen" ? "Forms.Document.NotDiscarded" : "Forms.Document.AlreadyResolved");
        }
        if (path is DocumentPath + "/reading" or DocumentPath + "/form-proposal") Add(409, "Forms.Document.BudgetExhausted");
        if (path == DocumentRecordPath)
        {
            Add(400, "Forms.Document.ValidationFailed", "values");
            Add(409, "Forms.Document.Duplicate");
            var captureErrors = new List<HttpContractError>();
            AddEntryErrors(EntrySubmitPath, HttpMethod.Post, captureErrors);
            var existing = errors.Select(error => (error.Status, error.Code)).ToHashSet();
            errors.AddRange(captureErrors.Where(error => existing.Add((error.Status, error.Code))));
        }
        if (path is DocumentPath + "/form-drafts" or FormAuthoringPath or CatalogAuthoringPath)
        {
            Add(400, "Forms.Proposal.NameInUse", "name");
            Add(404, "Forms.Proposal.NotFound");
            Add(409, "Forms.Proposal.Replaced");
            if (path != CatalogAuthoringPath) Add(409, "Forms.Definition.PrefixTaken", "prefix");
            if (path == FormAuthoringPath) Add(400, "Forms.Draft.CatalogUnavailable");
            if (path == DocumentPath + "/form-drafts") Add(404, "Forms.Template.NotFound");
        }
        if (path is CatalogApprovalPath or CatalogDiscardPath)
        {
            Add(404, "Forms.Catalog.NotFound");
            Add(409, "Forms.Catalog.NotProposed");
            errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
        }
        if (path is ReadingStatsPath or ReadingExamplesPath) Add(404, "Forms.Definition.NotFound");
        if (idempotent && path != DocumentRecordPath)
            errors.AddRange([HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"),
                HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"), HttpContractDocumentation.CoreError(409, "Request.InProgress")]);
        return errors;
    }

    private static void DescribeDocumentRecordBody(OpenApiDocument document, OpenApiOperation operation)
    {
        DescribeEntryUpload(document, operation);
        if (operation.RequestBody is not OpenApiRequestBody { Content: { } content } ||
            !content.TryGetValue("multipart/form-data", out var multipart) || multipart.Schema is not OpenApiSchema upload) return;
        var version = LogicInteger("0", "4294967295");
        var confirm = new OpenApiSchema { Type = JsonSchemaType.Boolean, Description = "Confirma cargar el documento vinculado a una respuesta repetida." };
        upload.Properties!.Remove("versionId");
        upload.Properties["version"] = version;
        upload.Properties["confirmRepeated"] = confirm;
        upload.Required!.Remove("versionId");
        upload.Required.Add("version");
        var json = new OpenApiMediaType
        {
            Schema = LogicObject(new Dictionary<string, IOpenApiSchema>
            { ["version"] = version, ["confirmRepeated"] = confirm }, "version")
        };
        AddDocumentExample(json, "repeat", """{"version":37,"confirmRepeated":true}""");
        content["application/json"] = json;
    }

    private static void DescribeDocumentExamples(string path, HttpMethod method, OpenApiOperation operation)
    {
        var request = path switch
        {
            DocumentsPath + "/search" or DocumentsPath + "/facets" => """{"states":["Proposed"],"search":"3150,25","page":1,"pageSize":50,"sort":"-receivedAtUtc"}""",
            DocumentPath when method == HttpMethod.Put => """{"values":{},"version":37}""",
            DocumentPath + "/reading" => """{"formId":"20000000-0000-4000-8000-000000000001","version":37}""",
            DocumentPath + "/discard" or DocumentPath + "/reopen" or CatalogApprovalPath => """{"version":37}""",
            DocumentPath + "/form-drafts" => """{"proposalId":"30000000-0000-4000-8000-000000000001"}""",
            FormAuthoringPath or CatalogAuthoringPath => """{"turnId":"40000000-0000-4000-8000-000000000001","proposalId":"30000000-0000-4000-8000-000000000001"}""",
            _ => null,
        };
        if (request is not null && operation.RequestBody?.Content?.TryGetValue("application/json", out var media) == true)
            AddDocumentExample(media, "e25.contract", request);

        var sample = path switch
        {
            DocumentsPath + "/search" or ReadingExamplesPath => """{"items":[],"page":1,"pageSize":50,"totalCount":0,"totalPages":0,"hasPrevious":false,"hasNext":false}""",
            DocumentsPath + "/facets" => """{"total":0,"states":[],"forms":[],"companies":[]}""",
            ReadingStatsPath => """{"confirmedRun":0,"precision":[]}""",
            DocumentRecordPath => """{"recordId":"20000000-0000-4000-8000-000000000001","displayNumber":"REC-000117","version":38}""",
            DocumentPath when method == HttpMethod.Get => """
                {"document":{"id":"10000000-0000-4000-8000-000000000001","fileName":"comprobante.pdf","mediaType":"application/pdf",
                  "sender":{"kind":"Contact"},"receivedAtUtc":"2026-11-08T10:30:00Z","state":"Unclassified","canReview":true,"version":37},
                  "fields":[],"candidateForms":[],"isReading":false,"requiresEntry":false}
                """,
            DocumentPath when method == HttpMethod.Put => """{"version":38}""",
            DocumentPath + "/reading" or DocumentPath + "/discard" or DocumentPath + "/reopen" or CatalogApprovalPath => """{"version":38}""",
            DocumentPath + "/form-proposal" => """
                {"proposalId":"30000000-0000-4000-8000-000000000001","content":{"name":"Comprobantes de transferencia","prefix":"CTR",
                  "submitLabel":"Registrar comprobante","audience":"Customers","questions":[],"titles":[]}}
                """,
            DocumentPath + "/form-drafts" or FormAuthoringPath => """
                {"id":"20000000-0000-4000-8000-000000000001","name":"Comprobantes de transferencia","prefix":"CTR","prefixLocked":false,
                  "audience":"Customers","submitLabel":"Registrar comprobante","questions":[],"titles":[],"canManage":true,"canPublish":true,
                  "hasConnectedNumber":true,"modifiedAtUtc":"2026-11-08T10:30:00Z","version":1,"hasRecords":false}
                """,
            CatalogAuthoringPath => """
                {"id":"50000000-0000-4000-8000-000000000001","name":"Motivos de devolución","source":"Manual","valueType":"Text",
                  "isActive":false,"usable":false,"canManage":true,"itemCounts":{"total":0,"active":0},"modifiedAtUtc":"2026-11-08T10:30:00Z",
                  "version":1,"fields":[],"presentation":{"title":["text"],"description":["detail"]},"presentationIssues":{"count":0,"examples":[]},
                  "proposal":{"channel":"home","requestedAtUtc":"2026-11-08T10:30:00Z"}}
                """,
            _ => null,
        };
        if (sample is not null)
            HttpContractDocumentation.AddJsonResponseExample(operation,
                path is DocumentPath + "/form-drafts" or FormAuthoringPath or CatalogAuthoringPath ? "201" : "200", "e25.contract", sample);
    }

    private static void AddDocumentExample(OpenApiMediaType media, string key, string json)
    {
        media.Examples ??= new Dictionary<string, IOpenApiExample>(StringComparer.Ordinal);
        media.Examples.TryAdd(key, new OpenApiExample { Value = JsonNode.Parse(json) });
    }

    private static void DescribeDocumentReadHeaders(string path, OpenApiOperation operation)
    {
        if (operation.Responses?.TryGetValue("200", out var value) != true || value is not OpenApiResponse response) return;
        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
        response.Headers["Cache-Control"] = new OpenApiHeader { Schema = LogicEnum("no-store") };
        if (path != DocumentPath + "/content") return;
        response.Headers["X-Content-Type-Options"] = new OpenApiHeader { Schema = LogicEnum("nosniff") };
        response.Content = new Dictionary<string, OpenApiMediaType>
        {
            ["application/octet-stream"] = new() { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" } },
        };
    }
}
