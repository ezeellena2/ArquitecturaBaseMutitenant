using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant;

/// <summary>Describe las operaciones, los errores y las condiciones de acceso del Asistente en OpenAPI.</summary>
internal sealed partial class AssistantContractContributor
{
    private const string Uploads = "Subida (ADR 0064 §2 y §4), antes de leer el cuerpo: sin cupo, el 429 de siempre (Assistant.Limit.DailyReached, MonthlyReached o PersonalMonthlyReached, con retryAfter) y no se guarda nada; otra subida de la misma persona en curso, 429 Assistant.Attachment.UploadBusy; la cola de la copia llena, 429 Assistant.Attachment.UploadQueueFull, los dos con retryAfter y Retry-After; el cuerpo tiene 120 s y después es 400 Assistant.Attachment.UploadTimedOut. La misma Idempotency-Key con otro archivo es 422 Request.IdempotencyKeyReused.";
    private const string Unavailable = "Una conversación que esta versión no puede leer (ADR 0064 §6) sale en el listado con available=false, sin título ni mensajes; su GET y su exportación son 409 Assistant.Conversation.Unavailable, un mensaje nuevo también (antes de reservar el cupo) y el DELETE la borra igual.";

    private static readonly HttpContractError[] ModuleErrors =
    [
        new(404, "Assistant.Conversation.NotFound", null, Resource("Assistant.Conversation.NotFound", "es"), Resource("Assistant.Conversation.NotFound", "en")),
        new(404, "Assistant.Attachment.NotFound", null, Resource("Assistant.Attachment.NotFound", "es"), Resource("Assistant.Attachment.NotFound", "en")),
        new(400, "Assistant.Settings.NotConfigured", null, Resource("Assistant.Settings.NotConfigured", "es"), Resource("Assistant.Settings.NotConfigured", "en")),
        new(400, "Assistant.Settings.KeyRejected", "apiKey", Resource("Assistant.Settings.KeyRejected", "es"), Resource("Assistant.Settings.KeyRejected", "en")),
        new(403, "Assistant.Settings.OwnKeyNotAllowed", "mode", Resource("Assistant.Settings.OwnKeyNotAllowed", "es"), Resource("Assistant.Settings.OwnKeyNotAllowed", "en")),
        new(400, "Assistant.Settings.AlertRecipientRequired", "mode", Resource("Assistant.Settings.AlertRecipientRequired", "es"), Resource("Assistant.Settings.AlertRecipientRequired", "en")),
        new(400, "Assistant.Model.NotAllowed", "modelId", Resource("Assistant.Model.NotAllowed", "es"), Resource("Assistant.Model.NotAllowed", "en")),
        new(409, "Assistant.Model.AlreadyExists", "providerModelId", Resource("Assistant.Model.AlreadyExists", "es"), Resource("Assistant.Model.AlreadyExists", "en")),
        new(404, "Assistant.Model.NotFound", null, Resource("Assistant.Model.NotFound", "es"), Resource("Assistant.Model.NotFound", "en")),
        new(400, "Assistant.Settings.PlatformLimitsReadOnly", "dailyMessageLimit", Resource("Assistant.Settings.PlatformLimitsReadOnly", "es"), Resource("Assistant.Settings.PlatformLimitsReadOnly", "en")),
        new(400, "Assistant.Notice.AcceptanceRequired", "noticeVersion", Resource("Assistant.Notice.AcceptanceRequired", "es"), Resource("Assistant.Notice.AcceptanceRequired", "en")),
        new(429, "Assistant.Limit.DailyReached", null, Resource("Assistant.Limit.DailyReached", "es"), Resource("Assistant.Limit.DailyReached", "en")),
        new(429, "Assistant.Limit.MonthlyReached", null, Resource("Assistant.Limit.MonthlyReached", "es"), Resource("Assistant.Limit.MonthlyReached", "en")),
        new(429, AssistantErrors.LimitPersonalMonthlyReachedCode, null, Resource(AssistantErrors.LimitPersonalMonthlyReachedCode, "es"), Resource(AssistantErrors.LimitPersonalMonthlyReachedCode, "en")),
        new(409, "Assistant.Turn.InProgress", null, Resource("Assistant.Turn.InProgress", "es"), Resource("Assistant.Turn.InProgress", "en")),
        new(404, "Assistant.Turn.NotFound", null, Resource("Assistant.Turn.NotFound", "es"), Resource("Assistant.Turn.NotFound", "en")),
        new(400, "Assistant.Attachment.UnsupportedType", "file", Resource("Assistant.Attachment.UnsupportedType", "es"), Resource("Assistant.Attachment.UnsupportedType", "en")),
        new(413, "Assistant.Attachment.TooLarge", "file", Resource("Assistant.Attachment.TooLarge", "es"), Resource("Assistant.Attachment.TooLarge", "en")),
        new(400, "Assistant.Attachment.TooMany", "attachmentIds", Resource("Assistant.Attachment.TooMany", "es"), Resource("Assistant.Attachment.TooMany", "en")),
        new(400, AssistantErrors.AttachmentTooManyPendingCode, "file", Resource(AssistantErrors.AttachmentTooManyPendingCode, "es"), Resource(AssistantErrors.AttachmentTooManyPendingCode, "en")),
        new(409, "Assistant.Attachment.AlreadyUsed", "attachmentIds", Resource("Assistant.Attachment.AlreadyUsed", "es"), Resource("Assistant.Attachment.AlreadyUsed", "en")),
        new(400, "Assistant.QuickQuery.NotAvailable", "key", Resource("Assistant.QuickQuery.NotAvailable", "es"), Resource("Assistant.QuickQuery.NotAvailable", "en")),
        new(503, "Assistant.Provider.Unavailable", null, Resource("Assistant.Provider.Unavailable", "es"), Resource("Assistant.Provider.Unavailable", "en")),
        new(400, "Assistant.Provider.ContextTooLarge", "text", Resource("Assistant.Provider.ContextTooLarge", "es"), Resource("Assistant.Provider.ContextTooLarge", "en")),
        new(500, "Assistant.Export.Failed", null, Resource("Assistant.Export.Failed", "es"), Resource("Assistant.Export.Failed", "en")),
        // Segunda parte de la base de la 12 (ADR 0064 §2, §4 y §6).
        new(429, "Assistant.Attachment.UploadBusy", null, Resource("Assistant.Attachment.UploadBusy", "es"), Resource("Assistant.Attachment.UploadBusy", "en")),
        new(429, "Assistant.Attachment.UploadQueueFull", null, Resource("Assistant.Attachment.UploadQueueFull", "es"), Resource("Assistant.Attachment.UploadQueueFull", "en")),
        new(400, "Assistant.Attachment.UploadTimedOut", null, Resource("Assistant.Attachment.UploadTimedOut", "es"), Resource("Assistant.Attachment.UploadTimedOut", "en")),
        new(409, "Assistant.Conversation.Unavailable", null, Resource("Assistant.Conversation.Unavailable", "es"), Resource("Assistant.Conversation.Unavailable", "en")),
        // Las propuestas de las acciones (ADR 0068 §9 y §10).
        new(404, AssistantErrors.ProposalNotFoundCode, null, Resource(AssistantErrors.ProposalNotFoundCode, "es"), Resource(AssistantErrors.ProposalNotFoundCode, "en")),
        new(409, AssistantErrors.ProposalUnavailableCode, null, Resource(AssistantErrors.ProposalUnavailableCode, "es"), Resource(AssistantErrors.ProposalUnavailableCode, "en")),
        new(409, AssistantErrors.ProposalAlreadyAppliedCode, null, Resource(AssistantErrors.ProposalAlreadyAppliedCode, "es"), Resource(AssistantErrors.ProposalAlreadyAppliedCode, "en")),
        new(409, AssistantErrors.ProposalNotAppliedCode, null, Resource(AssistantErrors.ProposalNotAppliedCode, "es"), Resource(AssistantErrors.ProposalNotAppliedCode, "en")),
        // Los reportes de los mensajes (ADR 0074, pilar 2).
        new(404, AssistantErrors.ReportNotFoundCode, null, Resource(AssistantErrors.ReportNotFoundCode, "es"), Resource(AssistantErrors.ReportNotFoundCode, "en")),
        new(409, AssistantErrors.ReportUnavailableCode, null, Resource(AssistantErrors.ReportUnavailableCode, "es"), Resource(AssistantErrors.ReportUnavailableCode, "en")),
        new(409, AssistantErrors.ReportTooManyRowsCode, null, Resource(AssistantErrors.ReportTooManyRowsCode, "es"), Resource(AssistantErrors.ReportTooManyRowsCode, "en")),
        new(404, "Assistant.Audio.NotFound", null, Resource("Assistant.Audio.NotFound", "es"), Resource("Assistant.Audio.NotFound", "en")),
        new(400, "Assistant.Audio.Unreadable", "file", Resource("Assistant.Audio.Unreadable", "es"), Resource("Assistant.Audio.Unreadable", "en")),
        new(409, "Assistant.Audio.NotReady", "audioRequestId", Resource("Assistant.Audio.NotReady", "es"), Resource("Assistant.Audio.NotReady", "en")),
        new(409, "Assistant.Audio.RequestConflict", "requestId", Resource("Assistant.Audio.RequestConflict", "es"), Resource("Assistant.Audio.RequestConflict", "en")),
    ];

    private static List<HttpContractError> Errors(string path, HttpMethod method)
    {
        var list = new List<HttpContractError>
        {
            HttpContractDocumentation.CoreError(400, "Validation.Failed"),
            HttpContractDocumentation.CoreError(401, "Http.Unauthorized"),
            HttpContractDocumentation.CoreError(403, "Http.Forbidden"),
            HttpContractDocumentation.CoreError(403, "Legal.AcceptanceRequired"),
            HttpContractDocumentation.CoreError(404, "Http.NotFound"),
            HttpContractDocumentation.CoreError(500, "General.Unexpected"),
        };
        // Las rutas de la propuesta no llevan Idempotency-Key propia: attempts y applied repiten sin efecto (ADR 0068 §10); la
        // descarga de un reporte tampoco, porque no crea ni envía.
        if (!IsProposal(path) && !IsReport(path) && method == HttpMethod.Post)
            list.AddRange([HttpContractDocumentation.CoreError(400, "Request.IdempotencyKeyRequired"),
                HttpContractDocumentation.CoreError(422, "Request.IdempotencyKeyReused"), HttpContractDocumentation.CoreError(409, "Request.InProgress")]);
        if (method == HttpMethod.Put || method == HttpMethod.Delete || path.Contains("/quick/", StringComparison.Ordinal) || path.EndsWith("/messages", StringComparison.Ordinal) || path.EndsWith("/attachments", StringComparison.Ordinal))
            list.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
        if (path == AudioPath && method == HttpMethod.Post)
        {
            list.Add(HttpContractDocumentation.CoreError(413, ApiErrorCodes.InvalidRequest, "file"));
        }
        if (method == HttpMethod.Post && path.EndsWith("/messages", StringComparison.Ordinal))
            list.Add(HttpContractDocumentation.CoreError(403, AccessErrors.WrongCode));
        foreach (var error in ModuleErrors)
            if (IsAudio(path) ? AppliesToAudio(error.Code, method) : IsOperations(path) ? AppliesToOperations(error.Code, method) : Applies(error.Code, path, method)) list.Add(error);
        foreach (var (field, key) in IsOperations(path) ? OperationsFields(method) : ValidationFields(path, method))
            list.Add(new HttpContractError(400, "Validation.Failed", field, Resource("Assistant.Validation." + key, "es"), Resource("Assistant.Validation." + key, "en")));
        return list;
    }

    private static bool Applies(string code, string path, HttpMethod method)
    {
        if (IsProposal(path)) return AppliesToProposal(code, path, method);
        if (IsReport(path)) return AppliesToReport(code, method);
        if (code is "Assistant.Audio.NotFound" or "Assistant.Audio.NotReady")
            return method == HttpMethod.Post && path.EndsWith("/messages", StringComparison.Ordinal);
        if (code == "Assistant.Conversation.NotFound") return IsChat(path) && path.Contains("/conversations/", StringComparison.Ordinal) || path.Contains("/quick/", StringComparison.Ordinal);
        if (code == "Assistant.Conversation.Unavailable") return method == HttpMethod.Get
            && (path.EndsWith("/conversations/{id}", StringComparison.Ordinal) || path.EndsWith("/conversations/{id}/export", StringComparison.Ordinal))
            || method == HttpMethod.Post && path.EndsWith("/conversations/{id}/messages", StringComparison.Ordinal);
        if (code.StartsWith("Assistant.Attachment.Upload", StringComparison.Ordinal)) return path.EndsWith("/attachments", StringComparison.Ordinal) && method == HttpMethod.Post;
        if (code == AssistantErrors.AttachmentTooManyPendingCode) return path.EndsWith("/attachments", StringComparison.Ordinal) && method == HttpMethod.Post;
        if (code.StartsWith("Assistant.Attachment.", StringComparison.Ordinal)) return path.Contains("/attachments", StringComparison.Ordinal) || path.EndsWith("/messages", StringComparison.Ordinal);
        if (code.StartsWith("Assistant.Turn.", StringComparison.Ordinal)) return path.EndsWith("/messages", StringComparison.Ordinal) || path.Contains("/turns/", StringComparison.Ordinal);
        if (code == "Assistant.Model.AlreadyExists") return path.Contains("/models", StringComparison.Ordinal) && method != HttpMethod.Get;
        if (code == "Assistant.Model.NotFound") return path.Contains("/models/", StringComparison.Ordinal);
        if (code == "Assistant.Model.NotAllowed") return path.EndsWith("/settings", StringComparison.Ordinal) && method == HttpMethod.Put || path.EndsWith("/messages", StringComparison.Ordinal);
        if (code == "Assistant.Settings.NotConfigured") return path.EndsWith("/messages", StringComparison.Ordinal);
        if (code.StartsWith("Assistant.Settings.", StringComparison.Ordinal)) return path.EndsWith("/settings", StringComparison.Ordinal) && method == HttpMethod.Put;
        // Sin cupo, una subida responde el mismo 429 antes de leer el cuerpo (ADR 0064 §2).
        if (code == AssistantErrors.LimitPersonalMonthlyReachedCode)
            return (path.EndsWith("/messages", StringComparison.Ordinal) || path.EndsWith("/attachments", StringComparison.Ordinal) && method == HttpMethod.Post)
                && path.StartsWith("/api/me/", StringComparison.Ordinal);
        if (code == AssistantErrors.LimitMonthlyReachedCode)
            return (path.EndsWith("/messages", StringComparison.Ordinal) || path.EndsWith("/attachments", StringComparison.Ordinal) && method == HttpMethod.Post)
                && !path.StartsWith("/api/me/", StringComparison.Ordinal);
        if (code.StartsWith("Assistant.Limit.", StringComparison.Ordinal)) return path.EndsWith("/messages", StringComparison.Ordinal)
            || path.EndsWith("/attachments", StringComparison.Ordinal) && method == HttpMethod.Post;
        if (code.StartsWith("Assistant.Provider.", StringComparison.Ordinal)) return path.EndsWith("/messages", StringComparison.Ordinal);
        if (code.StartsWith("Assistant.Notice.", StringComparison.Ordinal)) return IsChat(path) && method != HttpMethod.Get;
        if (code.StartsWith("Assistant.QuickQuery.", StringComparison.Ordinal)) return path.Contains("/quick/", StringComparison.Ordinal);
        return code == "Assistant.Export.Failed" && path.EndsWith("/export", StringComparison.Ordinal);
    }

    private static bool AppliesToProposal(string code, string path, HttpMethod method) => code == AssistantErrors.ProposalNotFoundCode
        || code == AssistantErrors.ProposalUnavailableCode && method == HttpMethod.Post
        || code == AssistantErrors.ProposalAlreadyAppliedCode && path.EndsWith("/attempts", StringComparison.Ordinal)
        || code == AssistantErrors.ProposalNotAppliedCode && path.EndsWith("/applied", StringComparison.Ordinal);

    /// <summary>La tarjeta solo puede no existir; la descarga, además, no estar disponible o pasar el tope.</summary>
    private static bool AppliesToReport(string code, HttpMethod method) => code == AssistantErrors.ReportNotFoundCode
        || (code == AssistantErrors.ReportUnavailableCode || code == AssistantErrors.ReportTooManyRowsCode) && method == HttpMethod.Post;

    private static IEnumerable<(string Field, string Key)> ValidationFields(string path, HttpMethod method)
    {
        if (method == HttpMethod.Put || method == HttpMethod.Delete) yield return ("version", "VersionRequired");
        if (path.EndsWith("/messages", StringComparison.Ordinal))
        { yield return ("text", "TextRequired"); yield return ("text", "TextTooLong"); yield return ("attachmentIds", "IdsInvalid"); yield return ("conversationVersion", "VersionRequired"); }
        if (path.Contains("/quick/", StringComparison.Ordinal)) yield return ("version", "QuickVersionInvalid");
        if (path.EndsWith("/attachments", StringComparison.Ordinal) && method == HttpMethod.Post)
        { yield return ("file", "FileInvalid"); yield return ("conversationVersion", "VersionRequired"); }
        if (path.EndsWith("/settings", StringComparison.Ordinal) && method == HttpMethod.Put)
        {
            yield return ("apiKey", "KeyRequired"); yield return ("apiKey", "KeyUnexpected"); yield return ("apiKey", "KeyTooLong"); yield return ("keyAction", "SelectionInvalid"); yield return ("effort", "SelectionInvalid"); yield return (path.StartsWith("/api/platform/", StringComparison.Ordinal) ? "defaultModelId" : "modelId", "Required"); yield return ("dailyMessageLimit", "LimitsInvalid"); yield return (path.StartsWith("/api/platform/", StringComparison.Ordinal) ? "monthlyOrganizationBudget" : "monthlyBudget", "PriceInvalid");
            if (path.StartsWith("/api/platform/", StringComparison.Ordinal)) { yield return ("allowedModelIds", "IdsInvalid"); yield return ("monthlyPersonalBudget", "PriceInvalid"); yield return ("personalEnabled", "Required"); yield return ("retentionDays", "LimitsInvalid"); } else yield return ("mode", "SelectionInvalid");
        }
        if (path.Contains("/models", StringComparison.Ordinal) && method != HttpMethod.Get)
        {
            yield return ("name", "Required"); yield return ("provider", "SelectionInvalid"); yield return ("providerModelId", "Required");
            yield return ("inputPricePerMillion", "PriceInvalid"); yield return ("outputPricePerMillion", "PriceInvalid"); yield return ("isActive", "Required");
            yield return ("technical", "Required");
            foreach (var field in new[] { "supportsText", "supportsTools", "supportsImages", "supportsPdf", "supportsAdaptiveThinking" })
                yield return ("technical." + field, "Required");
            yield return ("technical.efforts", "EffortsInvalid");
            foreach (var field in new[] { "maxInputTokens", "maxOutputTokens", "longContext.inputTokensThreshold" })
                yield return ("technical." + field, "TechnicalLimitsInvalid");
            foreach (var field in new[] { "cacheWrite5MinutesPricePerMillion", "cacheWrite1HourPricePerMillion", "cacheReadPricePerMillion",
                "longContext.inputPricePerMillion", "longContext.outputPricePerMillion", "longContext.cacheWrite5MinutesPricePerMillion",
                "longContext.cacheWrite1HourPricePerMillion", "longContext.cacheReadPricePerMillion" })
                yield return ("technical." + field, "TechnicalPriceInvalid");
        }
        if (path.Contains("/usage", StringComparison.Ordinal)) { yield return ("month", "MonthInvalid"); yield return ("page", "PageInvalid"); yield return ("pageSize", "PageInvalid"); }
        if (path.EndsWith("/policy", StringComparison.Ordinal) && method == HttpMethod.Put) { yield return ("allowOwnKey", "Required"); yield return ("reason", "Required"); }
        if (path.EndsWith("/notice", StringComparison.Ordinal)) yield return ("noticeVersion", "Required");
        if (path.Contains("/feedback", StringComparison.Ordinal)) yield return ("rating", "SelectionInvalid");
        if (method == HttpMethod.Put && IsChat(path) && path.Contains("/conversations/", StringComparison.Ordinal)) yield return ("title", "TitleTooLong");
    }

    private static string Description(string path, HttpMethod method)
    {
        if (path.EndsWith("/catalog", StringComparison.Ordinal))
            return "Catálogo del código instalado para los tres accesos. Requiere platform.assistant.read y no entra en una organización.";
        if (path.EndsWith("/capabilities", StringComparison.Ordinal))
            return "Capacidades del acceso actual. all=true exige assistant.configure en la organización o platform.assistant.read en Plataforma. En Personal devuelve 403 si se pide all=true.";
        if (IsProposal(path)) return ProposalDescription(path);
        if (IsOperations(path)) return OperationsDescription;
        if (IsAudio(path)) return method == HttpMethod.Post
            ? "Recibe una grabación para transcribirla con el cupo de IA de la organización. El mismo requestId y los mismos bytes reutilizan la transcripción."
            : "Lee el estado o el archivo privado de una grabación de quien pide, en la misma organización.";
        if (IsReport(path)) return path.EndsWith("/export", StringComparison.Ordinal)
            ? $"Descarga del reporte de un mensaje (ADR 0074, pilar 2), solo de quien pide: xlsx o csv (con ; y BOM), con la cultura de la cuenta y todas las filas hasta {AssistantTechnicalLimits.ReportExportRows}; más es 409 Assistant.Report.TooManyRows con maxRows. Vuelve a ejecutar la consulta guardada con los permisos de ahora: sin el dataset, el permiso, el módulo o con una persona dada de baja, 409 Assistant.Report.Unavailable con reason (dataset, module, permission o subject). La de otra persona u organización es 404 Assistant.Report.NotFound. Usa la cuota de la conversación."
            : $"Reporte de un mensaje (ADR 0074, pilar 2), solo de quien pide: la de otra persona u organización es 404 Assistant.Report.NotFound. Vuelve a ejecutar la consulta guardada con los permisos de ahora y devuelve columnas con su nombre en la cultura de quien pide, las primeras {AssistantTechnicalLimits.QuickRows} filas y totalRows. Si ya no se puede, 200 con unavailable (dataset, module, permission o subject), sin columnas ni filas; sin dataset, también sin título.";
        if (path.EndsWith("/messages", StringComparison.Ordinal)) return "POST SSE autenticado, sin EventSource anónimo. Primera admisión 200 text/event-stream; replay terminal 200 application/json TurnResult. Preflight antes de abrir stream; en curso 409. Sin copia de contenido en el store global.";
        if (path.Contains("/quick/", StringComparison.Ordinal)) return "Consulta fija sin IA, títulos automáticos, cuota ni costo; revalida permisos de la herramienta. DurableReference reconstruye el resultado privado tras revalidar dueño/lado/organización/legales/módulo/permisos.";
        if (path.EndsWith("/settings", StringComparison.Ordinal)) return "Clave write-only: keyAction keep/replace/clear; apiKey solo en replace, sin key/cipher en salidas o logs. OwnKey requiere política y Dueño activo con Email verificado utilizable. PlatformKey rechaza topes propios. Gestión Plataforma accesible sin clave de chat.";
        if (path.Contains("/usage", StringComparison.Ordinal)) return "Agregados mensuales paginados YYYY-MM; sin texto, conversationId, títulos ni archivos. Costo platform-key separado de own-key.";
        if (path.Contains("/attachments", StringComparison.Ordinal)) return $"Adjunto privado PNG/JPEG/WebP/PDF, un archivo multipart por upload, máximo {AssistantTechnicalLimits.MaxAttachmentBytes} bytes; hasta {AssistantTechnicalLimits.MaxAttachments} al consumir mensaje. Verificar firma y extensión. Pendiente hasta consumo, replay por referencia privada, sin storageKey o URL pública.";
        if (path.EndsWith("/export", StringComparison.Ordinal)) return "Descarga Markdown UTF-8 o PDF privada, no-store; solo conversación propia. Sin tool payloads, claves ni bytes originales de adjuntos; sin IA, cuota ni costo.";
        if (path.EndsWith("/notice", StringComparison.Ordinal)) return "Consentimiento explícito por usuario y versión, después de aceptar documentos legales vigentes; 204, sin inferir aceptación.";
        if (path.Contains("/turns/", StringComparison.Ordinal)) return "Stop idempotente y durable. RequestAborted cancela sólo al lector del stream; la admisión persistida continúa.";
        if (path.EndsWith("/policy", StringComparison.Ordinal)) return "Gestión global sin abrir conversaciones ni devolver claves. Ausente: allowOwnKey=false/version=0; PUT requiere motivo y SecurityEvent, revalida configuración/turnos.";
        if (path.Contains("/models", StringComparison.Ordinal)) return $"Catálogo Anthropic, precios no negativos en {AssistantContractPolicy.BillingCurrency}, unicidad provider/providerModelId. Datos técnicos completos obligatorios al crear/editar; lectura technical y technicalRevision nullable sólo para filas heredadas incompletas. Revisión calculada por servidor con las tarifas y capacidades efectivas. La selección usa la base actual sin archivo ni reinicio: activo, texto, herramientas, pensamiento adaptativo, esfuerzo admitido y capacidad mínima {AssistantTechnicalLimits.MaxInputTokens}/{AssistantTechnicalLimits.MaxOutputTokens}. Límites menores coherentes se guardan pero no se ofrecen para chat. Tarifas técnicas USD positivas con hasta seis decimales; contexto largo null o umbral menor que la entrada y cinco tarifas completas. Desactivar modelos referidos; sin endpoint de borrado.";
        if (path.EndsWith("/conversations", StringComparison.Ordinal)) return method == HttpMethod.Get
            ? "Cursor opaco ligado a lado/organización/dueño/filtro; orden LastActivityAtUtc/Id descendente, limit=20 máximo100."
            : "Crea sin IA, title=null/isSaved=false; 201 con Location. DurableReference no copia título al store global.";
        if (path.Contains("/feedback", StringComparison.Ordinal)) return "Solo respuesta assistant propia; up/down/null y versión. Sin detalle libre.";
        if (path.Contains("/conversations/", StringComparison.Ordinal)) return method == HttpMethod.Get
            ? "Conversación propia, mensajes cronológicos por cursor; limit=50 máximo100. Ajeno devuelve404."
            : "Edición/borrado con uint/xmin y owner firmado; borrar cancela turno y elimina textos/adjuntos con limpieza física diferida fiable.";
        return $"Estado efectivo: apagado404; habilitado sin clave configured=false. remainingMessages=null si >{AssistantTechnicalLimits.RemainingMessagesNotice}. Retención30 días salvo guardados, maxAttachmentBytes{AssistantTechnicalLimits.MaxAttachmentBytes}/maxAttachments{AssistantTechnicalLimits.MaxAttachments}. monthlyBudgetProgress siempre presente: Platform siempre null; Consumer oculta montos (monthlyBudget/usedCost/monthlyBudgetProgress null) y expone monthlyLimitReached + monthlyResetAtUtc del tope mensual global; Business usa costo registrado y presupuesto snapshot de la misma financiación efectiva y mes civil, sin reservas, suma de financiaciones ni recorte. NearLimit desde {AssistantTechnicalLimits.BudgetNearPercent}%; LimitReached desde 1. Presupuesto no aplicable/cero/null devuelve null. Sin configurar conserva precedencia y las consultas fijas siguen disponibles; State no garantiza admisión.";
    }

    private static string ProposalDescription(string path)
    {
        const string Common = "Propuesta de una acción (ADR 0068), solo de quien pide: la de otra persona u organización es 404 Assistant.Proposal.NotFound. ";
        if (path.EndsWith("/attempts", StringComparison.Ordinal)) return Common + "Devuelve la clave del intento de guardar ({idempotencyKey}) para el encabezado Idempotency-Key de la ruta que guarda; la misma mientras ese intento no termine en 4xx. Sin Idempotency-Key propia: repetirlo devuelve la misma clave. Con una clave de la propuesta que ya terminó en 2xx la marca aplicada y responde 409 Assistant.Proposal.AlreadyApplied con location; reemplazada, no disponible o sin confirmar, 409 Assistant.Proposal.Unavailable con su motivo.";
        if (path.EndsWith("/applied", StringComparison.Ordinal)) return Common + "La pantalla guardó: el servidor lo comprueba (al crear, una clave de la propuesta terminó en 2xx para esa persona y esa ruta; al quitar o dar de baja, el destino ya no se resuelve; al editar, version es la de ahora y distinta de la propuesta) y responde la propuesta aplicada. Sin poder comprobarlo, 409 Assistant.Proposal.NotApplied; reemplazada, no disponible o sin confirmar, 409 Assistant.Proposal.Unavailable.";
        return Common + "state (new, replaced, applied, unconfirmed o unavailable, con unavailableReason) y los nombres se calculan en cada lectura, con los permisos de ese momento y en la empresa de la acción; el destino y cada registro se vuelven a resolver con la fuente.";
    }

    private static void DescribeUploadsAndAvailability(OpenApiOperation operation, string path, HttpMethod method)
    {
        if (path.EndsWith("/attachments", StringComparison.Ordinal) && method == HttpMethod.Post) operation.Description += " " + Uploads;
        if (method == HttpMethod.Get && (path.EndsWith("/conversations/{id}", StringComparison.Ordinal) || path.EndsWith("/conversations", StringComparison.Ordinal)))
            operation.Description += " " + Unavailable;
    }
}
