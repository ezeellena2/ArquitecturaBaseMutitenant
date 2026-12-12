using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.OpenApi;
using FormsPermissions = ArquitecturaBaseMultitenant.Domain.Authorization.Permissions.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal sealed partial class FormsContractContributor
{
    private const string FormPath = FormsPrefix + "/{id}";
    private const string WorkflowRecordPath = FormPath + "/records/{recordId}";
    private const string WorkflowOwnRecordPath = FormPath + "/own-records/{recordId}";
    private const string CorrectionOptions = "/correction/questions/{fieldId}/options";
    private const int ReasonLength = 500;

    private static string? WorkflowPermission(string path)
    {
        var sharedPath = SharedRecordPath(path);
        var tail = path.StartsWith(FormPath + "/", StringComparison.Ordinal) ? path[(FormPath.Length + 1)..] : string.Empty;
        if (path == FormsPrefix + "/pending" || tail is "records/{recordId}/decision"
            || tail == "approvals" || tail.StartsWith("approvals/", StringComparison.Ordinal))
            return FormsPermissions.ApprovalsDecide;
        if (tail is "rules" or "pdf-design" or "pdf-design/preview" || tail.StartsWith("rules/", StringComparison.Ordinal)
            || tail.StartsWith("records/{recordId}/executions/", StringComparison.Ordinal))
            return FormsPermissions.RulesManage;
        if (path is WorkflowOwnRecordPath + CorrectionOptions or WorkflowOwnRecordPath + "/history" or WorkflowOwnRecordPath + "/pdf"
            or WorkflowOwnRecordPath + "/correction" or WorkflowOwnRecordPath + "/corrections" or WorkflowOwnRecordPath + "/void")
            return FormsPermissions.RecordsCreate;
        return sharedPath switch
        {
            WorkflowRecordPath + "/history" or WorkflowRecordPath + "/pdf" or WorkflowRecordPath + "/workflow" => FormsPermissions.RecordsRead,
            WorkflowRecordPath + CorrectionOptions or WorkflowRecordPath + "/correction" or WorkflowRecordPath + "/corrections" or WorkflowRecordPath + "/void" => FormsPermissions.RecordsCorrect,
            _ => null,
        };
    }

    private static void DescribeWorkflowOperations(OpenApiDocument document)
    {
        foreach (var (path, item) in document.Paths)
        {
            if (WorkflowPermission(path) is not { } permission) continue;
            foreach (var (method, operation) in item.Operations ?? [])
            {
                var sharedPath = SharedRecordPath(path);
                var correction = sharedPath == WorkflowRecordPath + "/corrections";
                var idempotent = method == HttpMethod.Post && sharedPath != FormPath + "/pdf-design/preview";
                HttpContractDocumentation.Describe(document, path, method, WorkflowDescription(path, method),
                    WorkflowErrors(sharedPath, method, idempotent, operation, path != sharedPath), idempotent, authenticated: true);
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create("business")!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(new JsonArray(JsonValue.Create(permission)));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create("feature:forms")!);
                if (idempotent)
                    operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(JsonValue.Create(
                        correction ? nameof(Idempotency.IdempotencyMode.DurableReference) : "BufferedJson")!);
                if (correction)
                {
                    DescribeEntryUpload(document, operation, correction: true);
                    DescribeEntryConflict(document, operation);
                }
                if (sharedPath.EndsWith("/pdf", StringComparison.Ordinal) || sharedPath == FormPath + "/pdf-design/preview")
                    DescribeWorkflowPdf(operation);
                DescribeWorkflowQuery(operation);
                if (sharedPath.EndsWith(CorrectionOptions, StringComparison.Ordinal))
                    DescribeEntryOperation(document, EntryOptionsPath, method, operation);
                DescribeWorkflowExample(sharedPath, method, operation);
                foreach (var response in operation.Responses?.Values.AsEnumerable() ?? [])
                    if (response.Content?.ContainsKey("application/json") == true)
                    { response.Content.Remove("text/plain"); response.Content.Remove("text/json"); }
            }
        }
    }

    private static string WorkflowDescription(string path, HttpMethod method)
    {
        var own = path.StartsWith(WorkflowOwnRecordPath, StringComparison.Ordinal) ? " Solo se accede a una respuesta propia." : string.Empty;
        return SharedRecordPath(path) switch
        {
            FormPath + "/rules" when method == HttpMethod.Put =>
                "Guarda una revisión inmutable. Si esta regla cita preguntas o usa el PDF, también pide formrecords.read.",
            FormPath + "/rules" => "Reglas vigentes, preguntas y opciones referenciadas. hasPublishedVersion indica si el formulario tiene una versión publicada, también si está dado de baja.",
            FormPath + "/rules/revisions" => "Historial paginado de revisiones, de la más nueva a la más vieja.",
            FormPath + "/rules/revisions/{revision}" => "Reglas de la revisión solicitada y las etiquetas de sus preguntas.",
            FormPath + "/rules/options/roles" => "Roles de organización que pueden elegirse en la regla.",
            FormPath + "/rules/options/members" => "Miembros activos, sin direcciones ni teléfonos.",
            FormPath + "/rules/options/templates" => "Plantillas aprobadas con su idioma, variables y si tienen encabezado de documento.",
            FormPath + "/rules/questions/{fieldId}/options" => "Opciones vigentes del catálogo de esa pregunta. No expone otros catálogos ni campos de sus opciones.",
            FormPath + "/pdf-design" => "Diseño de la copia A4 y su revisión. El diseño se guarda por separado de las reglas.",
            FormPath + "/pdf-design/preview" => "PDF de ejemplo en el idioma del pedido, sin guardar una copia.",
            FormsPrefix + "/pending" => "Formularios con tareas que puede decidir quien consulta.",
            FormPath + "/approvals" => "Tareas que puede decidir quien consulta, de la más antigua a la más nueva.",
            FormPath + "/approvals/{taskId}" => "Tarea que puede decidir quien consulta: nombre del formulario, versión requerida al decidir y si el rechazo exige motivo. Sin permiso de leer respuestas, respondent es null. Nunca incluye valores.",
            FormPath + "/approvals/{taskId}/continuation" => "Hasta diez tareas desde la indicada, y la posición dentro de la cola.",
            WorkflowRecordPath + "/decision" => "Aprueba o rechaza una tarea; al rechazar, el motivo es obligatorio si lo exige la regla sellada.",
            WorkflowRecordPath + "/workflow" => "Revisión aplicada, tarea, actividad y copia PDF confirmada. Los reintentos y las revisiones de entrega se devuelven por cursor, de los más nuevos a los más viejos.",
            WorkflowRecordPath + "/executions/{executionId}/retry" => "Reintenta solo una ejecución recuperable.",
            WorkflowRecordPath + "/executions/{executionId}/recipients/{recipientId}/retry" => "Reintenta el aviso solo para ese destinatario.",
            WorkflowRecordPath + "/pdf" => "Copia PDF confirmada, en el idioma de la cuenta." + own,
            WorkflowRecordPath + "/history" => "Historial de correcciones, de la más nueva a la más vieja." + own,
            WorkflowRecordPath + "/correction" => "Preguntas de la versión activa, respuestas trasladadas y archivos conservados." + own,
            WorkflowRecordPath + CorrectionOptions => "Opciones de la pregunta usando los filtros de quien cargó la respuesta original. También funciona con un formulario dado de baja." + own,
            WorkflowRecordPath + "/corrections" => "Guarda una corrección con el mismo número. La original queda en el historial." + own,
            WorkflowRecordPath + "/void" => "Anula la respuesta y conserva su número e historial." + own,
            _ => string.Empty,
        };
    }

    private static List<HttpContractError> WorkflowErrors(string path, HttpMethod method, bool idempotent, OpenApiOperation operation, bool own)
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

        if (operation.Responses?.ContainsKey("501") == true)
            errors.Add(HttpContractDocumentation.CoreError(501, ContractErrors.NotImplementedCode));
        if (operation.Responses?.ContainsKey("400") == true)
        {
            var bindingError = path is WorkflowRecordPath + "/pdf" or WorkflowRecordPath + "/corrections" or WorkflowRecordPath + "/void"
                or FormPath + "/rules" or FormPath + "/pdf-design" or FormPath + "/pdf-design/preview"
                || path.EndsWith("/retry", StringComparison.Ordinal);
            errors.Add(HttpContractDocumentation.CoreError(400, bindingError ? ApiErrorCodes.InvalidRequest : "Validation.Failed"));
        }
        if (path == WorkflowRecordPath + "/workflow" && operation.Responses?.ContainsKey("400") == true)
            errors.Add(HttpContractDocumentation.CoreError(400, ApiErrorCodes.InvalidRequest));
        if (idempotent)
            errors.AddRange([HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"),
                HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"),
                HttpContractDocumentation.CoreError(409, "Request.InProgress")]);
        if (operation.Responses?.ContainsKey("409") == true && method != HttpMethod.Get)
            errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict",
                path == FormPath + "/rules" || path == FormPath + "/pdf-design" ? "revision" : "version"));

        if (path == WorkflowRecordPath + "/decision" || path == FormPath + "/approvals"
            || path.StartsWith(FormPath + "/approvals/", StringComparison.Ordinal))
            Add(404, "Forms.Approval.NotFound");
        else if (path.StartsWith(WorkflowRecordPath, StringComparison.Ordinal))
            Add(404, "Forms.Record.NotFound");
        else if (path.StartsWith(FormPath, StringComparison.Ordinal))
            Add(404, "Forms.Definition.NotFound");
        if (path == FormPath + "/rules" && method == HttpMethod.Put)
        {
            Add(400, "Forms.Rules.Invalid", "rules");
            Add(400, "Forms.Rules.TooMany", "rules");
            Add(400, "Forms.Rules.PlaceholderInvalid", "rules.{i}.actions.{j}");
            Add(400, "Forms.Rules.OptionUnavailable", "rules.{i}.conditions.{j}");
            Add(403, "Forms.Rules.RecordsReadRequired");
        }
        if (path == FormPath + "/rules/revisions/{revision}")
            Add(404, "Forms.Rules.RevisionNotFound");
        if (path == FormPath + "/rules/questions/{fieldId}/options")
            Add(404, "Forms.Rules.QuestionNotFound");
        if (path == FormPath + "/pdf-design/preview" || path == FormPath + "/pdf-design" && method == HttpMethod.Put)
            Add(400, "Forms.PdfDesign.Invalid", "design");
        if (path == WorkflowRecordPath + "/decision")
        {
            errors.Add(HttpContractDocumentation.CoreError(400, ApiErrorCodes.InvalidRequest));
            Add(409, "Forms.Approval.AlreadyDecided");
            Add(403, "Forms.Approval.OwnRecord");
            Add(403, "Forms.Approval.RoleRequired");
            Add(400, "Forms.Approval.ReasonRequired", "reason");
        }
        if (path.EndsWith("/retry", StringComparison.Ordinal))
            Add(409, "Forms.Execution.NotRetryable");
        if (path == WorkflowRecordPath + "/pdf")
            Add(404, "Forms.Record.PdfNotFound");
        if (path is WorkflowRecordPath + CorrectionOptions or WorkflowRecordPath + "/corrections" or WorkflowRecordPath + "/correction" or WorkflowRecordPath + "/void")
        {
            if (own) Add(409, "Forms.Record.NotCorrectable");
            Add(409, "Forms.Record.Superseded");
            Add(409, "Forms.Record.AlreadyVoided");
            Add(403, FormRecordErrors.NotAllowedCode);
            if (path != WorkflowRecordPath + "/void") Add(409, FormDefinitionErrors.NotPublishedCode);
            if (method == HttpMethod.Post)
            {
                Add(400, "Forms.Record.ReasonRequired", "reason");
                Add(400, "Forms.Record.ReasonTooLong", "reason");
            }
        }
        if (path == WorkflowRecordPath + "/corrections")
        {
            var entryErrors = new List<HttpContractError>();
            AddEntryErrors(EntrySubmitPath, method, entryErrors);
            var seen = errors.Select(error => (error.Status, error.Code)).ToHashSet();
            errors.AddRange(entryErrors.Where(error => error.Code is not ("Forms.Entry.Deactivated" or "Forms.Entry.NotForEmployees" or "Forms.Record.ReplayConflict")
                && seen.Add((error.Status, error.Code))));
        }
        if (path == WorkflowRecordPath + CorrectionOptions)
        {
            var entryErrors = new List<HttpContractError>();
            AddEntryErrors(EntryOptionsPath, method, entryErrors);
            var seen = errors.Select(error => (error.Status, error.Code)).ToHashSet();
            errors.AddRange(entryErrors.Where(error => error.Code is not ("Forms.Entry.Deactivated" or "Forms.Entry.NotForEmployees")
                && seen.Add((error.Status, error.Code))));
        }
        return errors;
    }

    private static void DescribeWorkflowPdf(OpenApiOperation operation)
    {
        if (operation.Responses?.TryGetValue("200", out var value) != true || value is not OpenApiResponse response) return;
        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
        response.Headers["Cache-Control"] = new OpenApiHeader { Schema = LogicEnum("no-store") };
        response.Headers["X-Content-Type-Options"] = new OpenApiHeader { Schema = LogicEnum("nosniff") };
        response.Headers["Content-Disposition"] = new OpenApiHeader
        {
            Description = "inline, con el nombre del documento también en UTF-8 (filename*).",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String },
        };
        if (response.Content?.TryGetValue("application/pdf", out var media) == true)
            media.Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" };
    }

    private static void DescribeWorkflowQuery(OpenApiOperation operation)
    {
        DescribeEntryQuery(operation, "page", LogicInteger("1", "1000000"));
        DescribeEntryQuery(operation, "pageSize", new OpenApiSchema
        {
            Type = JsonSchemaType.Integer,
            Default = JsonValue.Create(PagedRequest.DefaultPageSize),
            Enum = [.. PagedRequest.AllowedPageSizes.Select(size => (JsonNode)JsonValue.Create(size)!)],
        });
        DescribeEntryQuery(operation, "search", new OpenApiSchema { Type = JsonSchemaType.String, MaxLength = PagedRequest.MaxSearchLength });
        DescribeEntryQuery(operation, "documentId", LogicFieldId("Copia de una acción confirmada en la actividad de esta respuesta."));
        DescribeEntryQuery(operation, "direction", LogicEnum("next", "previous"));
        DescribeEntryQuery(operation, "limit", LogicInteger("1", "10"));
        DescribeEntryQuery(operation, "deliveryAfter", new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Pattern = "^[A-Za-z0-9_-]+$",
            Description = "Cursor opaco de la página anterior del historial de entregas.",
        });
        DescribeEntryQuery(operation, "deliveryLimit", new OpenApiSchema
        {
            Type = JsonSchemaType.Integer,
            Minimum = "1",
            Maximum = "100",
            Default = JsonValue.Create(CursorRequest.DefaultLimit),
        });
    }

    private static void DescribeWorkflowExample(string path, HttpMethod method, OpenApiOperation operation)
    {
        if (operation.Responses?.TryGetValue("200", out var response) != true
            || response?.Content?.TryGetValue("application/json", out var media) != true || media is null) return;
        var sample = path switch
        {
            FormPath + "/rules" or FormPath + "/pdf-design" when method == HttpMethod.Put => """{"revision":2}""",
            FormPath + "/rules" or FormPath + "/rules/revisions/{revision}" =>
                """{"name":"Visita a cliente","revision":1,"rules":[],"questions":[{"fieldId":"10000000-0000-4000-8000-000000000001","type":"Choice","label":"¿Se concretó la venta?","choices":[{"choiceId":"10000000-0000-4000-8000-000000000002","label":"Sí"}]}],"selectedOptions":{"roles":[],"members":[],"templates":[],"questionOptions":[]},"hasPublishedVersion":true}""",
            FormPath + "/pdf-design" =>
                """{"design":{"name":"Visita a cliente","style":"Classic","includeOrganizationHeader":true,"sections":[],"includePhotos":false,"includeApprover":true,"signatures":[]},"revision":1,"organization":{"name":"Acme"}}""",
            FormPath + "/approvals/{taskId}" =>
                """{"taskId":"10000000-0000-4000-8000-000000000001","recordId":"10000000-0000-4000-8000-000000000002","displayNumber":"VIS-000126","submittedAtUtc":"2026-12-01T13:00:00Z","roleName":"Supervisor","respondent":null,"version":1,"reasonRequired":true,"formName":"Visita a cliente"}""",
            FormPath + "/approvals/{taskId}/continuation" => """{"items":[],"position":1,"total":1}""",
            WorkflowRecordPath + "/decision" => """{"version":2,"state":"Approved"}""",
            WorkflowRecordPath + "/workflow" => """{"ruleRevision":1,"activity":[]}""",
            WorkflowRecordPath + "/correction" =>
                """{"versionId":"10000000-0000-4000-8000-000000000001","versionNumber":4,"name":"Visita a cliente","submitLabel":"Guardar corrección","maxFileBytes":10485760,"questions":[],"titles":[],"answers":{},"rows":[],"files":[],"version":1}""",
            WorkflowRecordPath + "/corrections" =>
                """{"recordId":"10000000-0000-4000-8000-000000000002","displayNumber":"VIS-000126","submittedAtUtc":"2026-12-01T13:00:00Z","calculations":[],"version":2}""",
            WorkflowRecordPath + "/void" or WorkflowRecordPath + "/executions/{executionId}/retry"
                or WorkflowRecordPath + "/executions/{executionId}/recipients/{recipientId}/retry" => """{"version":2}""",
            _ => """{"items":[],"page":1,"pageSize":50,"totalCount":0,"totalPages":0,"hasPrevious":false,"hasNext":false}""",
        };
        media.Examples ??= new Dictionary<string, IOpenApiExample>(StringComparer.Ordinal);
        media.Examples.TryAdd("e21.contract", new OpenApiExample { Value = JsonNode.Parse(sample) });
    }

    private static void DescribeWorkflowSchemas(OpenApiDocument document, IDictionary<string, IOpenApiSchema> schemas)
    {
        const int ruleSteps = FormRuleSet.MaxRules * FormRuleSet.MaxSteps;
        (string Schema, string Property, int MaxItems)[] bounds =
        [
            (nameof(FormRulesUpdateHttpRequest), "rules", FormRuleSet.MaxRules),
            (nameof(FormRulesResponse), "rules", FormRuleSet.MaxRules),
            (nameof(FormRulesResponse), "questions", FormDraft.MaxQuestions + 1),
            (nameof(FormRuleQuestionResponse), "choices", FormLimits.MaxQuestionOptions),
            (nameof(FormRule), "conditions", FormRuleSet.MaxSteps),
            (nameof(FormRule), "actions", FormRuleSet.MaxSteps),
            (nameof(FormRuleCondition), "values", FormRecordCondition.MaxValues),
            (nameof(FormRuleSelectedOptionsResponse), "members", ruleSteps),
            (nameof(FormRuleSelectedOptionsResponse), "roles", ruleSteps),
            (nameof(FormRuleSelectedOptionsResponse), "templates", ruleSteps),
            (nameof(FormRuleSelectedOptionsResponse), "questionOptions", ruleSteps * FormRecordCondition.MaxValues),
            (nameof(FormPdfDesign), "sections", FormDraft.MaxTitles),
            (nameof(FormPdfDesign), "signatures", 3),
            (nameof(FormPdfSection), "fieldIds", FormDraft.MaxQuestions + 1),
            (nameof(FormRecordCorrectionResponse), "files", StructuredRecordFileResponse.MaxFilesPerResponse),
            (nameof(FormRecordCorrectionResponse), "questions", FormDraft.MaxQuestions + 1),
            (nameof(FormRecordCorrectionResponse), "titles", FormDraft.MaxTitles),
            (nameof(FormRecordWorkflowResponse), "activity", ruleSteps + 3),
            (nameof(FormDashboardResponse), "states", Enum.GetValues<FormRecordState>().Length),
            (nameof(FormApprovalContinuationResponse), "items", FormApprovalContinuationRequest.MaxLimit),
        ];
        foreach (var (schema, property, maxItems) in bounds)
            if (Property(schemas, schema, property) is { } value) value.MaxItems = maxItems;
        foreach (var name in new[] { nameof(FormApprovalDecisionHttpRequest), nameof(FormRecordVoidHttpRequest) })
            if (Property(schemas, name, "reason") is { } reason) reason.MaxLength = ReasonLength;
        if (Property(schemas, nameof(FormRecordCorrectionResponse), "answers") is { } answers)
            answers.AdditionalProperties = new OpenApiSchema
            {
                AnyOf = [new OpenApiSchemaReference(RecordValueName, document), new OpenApiSchema { Type = JsonSchemaType.Null }],
            };
        if (Property(schemas, nameof(FormRecordCorrectionResponse), "rows") is { } rows)
        {
            rows.Items = new OpenApiSchemaReference(RowItemName, document);
            rows.MaxItems = Domain.Forms.FormDraftLogic.MaxRows;
        }
    }

    private static void DescribeWorkflowChanges(OpenApiDocument document, string path, HttpMethod method, OpenApiOperation operation)
    {
        if (method == HttpMethod.Get && path is FormsPrefix or FormsPrefix + "/overview")
        {
            if (document.Components?.Schemas is { } schemas)
                foreach (var name in new[] { "FormStatusFilter", "FormOverviewStatusFilter" })
                    if (LogicSchema(schemas, name) is { } status)
                    {
                        status.Enum = [.. (status.Enum ?? []).Where(value => value is not JsonValue literal
                            || literal.GetValue<string>() != "pendingApproval")];
                        ExtendLogicEnum(status, "pendingApproval");
                    }
            if (operation.Parameters?.OfType<OpenApiParameter>().FirstOrDefault(parameter =>
                string.Equals(parameter.Name, "sort", StringComparison.OrdinalIgnoreCase)) is { } sort)
                sort.Description += " pending y -pending cuentan tareas que puede decidir quien consulta. Ese orden y pendingApproval devuelven 403 sin formapprovals.decide.";
        }
        if (method == HttpMethod.Post && (path.EndsWith("/search", StringComparison.Ordinal)
            || path.EndsWith("/navigation", StringComparison.Ordinal) || path.EndsWith("/export", StringComparison.Ordinal)))
            operation.Description += " Admite sort por state, corrected y unresolvedActions, con - delante para el orden inverso.";
    }
}
