using System.Globalization;
using System.Resources;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Invitations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

/// <summary>Documenta las rutas de atención (E11, y los formularios por WhatsApp de la E14): acceso, permiso, módulo, errores y topes de las listas anidadas.</summary>
internal sealed partial class WhatsAppAttentionContractContributor(IEnumerable<IErrorTextSource> errorTextSources) : IHttpContractContributor
{
    private static readonly ResourceManager Resources = new("ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources.WhatsAppTexts", typeof(WhatsAppWebhookRequest).Assembly);

    private static readonly (string Schema, string Property, int MaxItems)[] Bounds =
    [
        ("WhatsAppBotResponse", "menu", WhatsAppFeature.MaxMenuOptions), ("PlatformWhatsAppBotResponse", "menu", WhatsAppFeature.MaxMenuOptions),
        ("WhatsAppBotSchedule", "days", 7), ("WhatsAppBotScheduleInput", "days", 7),
        ("UpdateWhatsAppBotHttpRequest", "menu", WhatsAppFeature.MaxMenuOptions), ("UpdatePlatformWhatsAppBotHttpRequest", "menu", WhatsAppFeature.MaxMenuOptions),
        ("WhatsAppContactResponse", "tags", WhatsAppFeature.MaxContactTags), ("UpdateWhatsAppContactHttpRequest", "tags", WhatsAppFeature.MaxContactTags),
        ("WhatsAppConversationRowResponse", "tags", WhatsAppFeature.MaxContactTags),
        ("WhatsAppTemplateResponse", "variables", WhatsAppFeature.MaxTemplateVariables), ("WhatsAppTemplateOptionResponse", "variables", WhatsAppFeature.MaxTemplateVariables),
        ("SendWhatsAppTemplateHttpRequest", "variables", WhatsAppFeature.MaxTemplateVariables), ("CreateWhatsAppTemplateHttpRequest", "variables", WhatsAppFeature.MaxTemplateVariables),
        ("CreateWhatsAppBroadcastHttpRequest", "variables", WhatsAppFeature.MaxTemplateVariables), ("WhatsAppBroadcastResponse", "variables", WhatsAppFeature.MaxTemplateVariables),
        ("WhatsAppPhoneImportHttpRequest", "phones", WhatsAppFeature.MaxPhoneImport), ("WhatsAppPhoneImportPreviewHttpRequest", "phones", WhatsAppFeature.MaxPhoneImport),
        ("WhatsAppPhoneImportPreviewResponse", "rows", WhatsAppFeature.MaxPhoneImport),
        ("CreateWhatsAppTeamHttpRequest", "memberIds", WhatsAppFeature.MaxTeamMembers), ("UpdateWhatsAppTeamHttpRequest", "memberIds", WhatsAppFeature.MaxTeamMembers),
        ("WhatsAppTeamDetailResponse", "members", WhatsAppFeature.MaxTeamMembers), ("WhatsAppTeamResponse", "memberPreview", WhatsAppFeature.MaxMemberPreview),
        ("WhatsAppTemplateResponse", "languages", WhatsAppFeature.MaxTemplateLanguages),
        ("WhatsAppNumberSelectionResponse", "candidates", 100),
        ("WhatsAppAssistantConsentResponse", "phones", WhatsAppFeature.MaxAccountPhones), ("WhatsAppMemberAssistantResponse", "phones", WhatsAppFeature.MaxAccountPhones),
        ("WhatsAppChatMessageFormResponse", "values", WhatsAppFeature.MaxFlowQuestions),
        ("WhatsAppChatMessageFormResponse", "files", StructuredRecordFileResponse.MaxFilesPerResponse),
        ("WhatsAppFormDocumentPrefillResponse", "fieldLabels", WhatsAppFeature.MaxFlowQuestions),
    ];

    private static readonly (string Schema, string Property, int MaxLength)[] Lengths =
    [
        ("WhatsAppBotMenuOptionInput", "label", WhatsAppTextLimits.MenuLabel), ("WhatsAppBotMenuOptionInput", "reply", WhatsAppTextLimits.BotText),
        ("WhatsAppTemplateVariableInput", "label", TextLimits.ShortName), ("WhatsAppTemplateVariableInput", "example", WhatsAppTextLimits.TemplateVariable),
        ("WhatsAppTemplateVariableResponse", "label", TextLimits.ShortName), ("WhatsAppTemplateVariableResponse", "example", WhatsAppTextLimits.TemplateVariable),
        ("WhatsAppAudienceInput", "tag", WhatsAppTextLimits.Tag),
        ("SendWhatsAppFormHttpRequest", "text", WhatsAppTextLimits.FlowMessageBody),
    ];

    public void Describe(OpenApiDocument document)
    {
        if (document.Components?.Schemas is { } schemas)
        {
            foreach (var (schema, property, maxItems) in Bounds)
                if (Property(schemas, schema, property) is { } value) value.MaxItems = maxItems;
            foreach (var (schema, property, maxLength) in Lengths)
                if (Property(schemas, schema, property) is { } value) value.MaxLength = maxLength;
            foreach (var (schema, property) in new[] { ("UpdateWhatsAppContactHttpRequest", "tags"), ("WhatsAppContactResponse", "tags"), ("WhatsAppConversationRowResponse", "tags") })
                if (Property(schemas, schema, property)?.Items is OpenApiSchema item) item.MaxLength = WhatsAppTextLimits.Tag;
            foreach (var schema in new[] { "SendWhatsAppTemplateHttpRequest", "CreateWhatsAppBroadcastHttpRequest", "WhatsAppBroadcastResponse" })
                if (Property(schemas, schema, "variables")?.Items is OpenApiSchema item) item.MaxLength = WhatsAppTextLimits.TemplateVariable;
            if (Property(schemas, "WhatsAppPhoneImportHttpRequest", "consentConfirmed") is { } consent)
                consent.Description = "Obligatorio en true: quien carga confirma que la persona aceptó recibir mensajes por WhatsApp (decisión 179). "
                    + "Si falta o es false responde 400 WhatsApp.PhoneImport.ConsentRequired en consentConfirmed y no manda nada. La vista previa no lo pide.";
            DescribeMoney(schemas);
            DescribeUncertain(schemas);
            DescribeSettings(schemas);
            DescribeFormSchemas(document, schemas);
            DescribePersonalMessagesWithoutFiles(document, schemas);
            DescribeLocationMessages(document, schemas);
            DescribeConversationAgentSchemas(schemas);
            DescribeAgentManagement(document, schemas);
        }

        foreach (var (path, item) in document.Paths.Where(pair => IsOwnPath(pair.Key)))
            foreach (var (method, operation) in item.Operations ?? [])
            {
                if (DescribeAgentRoute(document, path, method, operation)) continue;
                var errors = Errors(path, method);
                if (operation.Responses?.ContainsKey("501") == true)
                    errors.Add(HttpContractDocumentation.CoreError(501, ContractErrors.NotImplementedCode));
                HttpContractDocumentation.Describe(document, path, method,
                    "Atención por WhatsApp (ADR 0038). La organización sale del token y el número de Meta; nunca del cuerpo.",
                    errors, idempotent: method == HttpMethod.Post && IsCreation(path), authenticated: true);
                Append(operation, Description(path));
                if (path == "/api/me/whatsapp/chats")
                    Append(operation, "Organizaciones de la cuenta, chats vinculados o pendientes y vigencia de su ventana de avisos.");
                if (path == "/api/me/whatsapp/chats/{linkId}/code")
                    Append(operation, "Envía un código al teléfono verificado de la cuenta y cuenta en su tope diario.");
                if (path == "/api/me/whatsapp/chats/{linkId}/link")
                    Append(operation, "Verifica el código y vincula el chat. El linkId de una fila vinculada se puede usar en DELETE /api/me/whatsapp/conversations/{id}/link.");
                DescribeAssistantConsent(path, operation);
                DescribePersonalChatContractExamples(path, operation);
                if (method == HttpMethod.Get && path.EndsWith("/forms", StringComparison.Ordinal))
                    Append(operation, " En E19, optionCounts y offerProblems incluyen las preguntas de catálogo del bloque con sus filtros por destinatario.");
                operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
                operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create(AccessOf(path))!);
                operation.Extensions["x-permissions"] = new JsonNodeExtension(new JsonArray(Permission(path, method) is { } permission ? [JsonValue.Create(permission)] : []));
                operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create(path.StartsWith("/api/platform/", StringComparison.Ordinal)
                    ? "installed-management" : "feature:" + WhatsAppFeature.Key)!);
                LimitTags(operation);
                DescribeChatFiles(operation, path, method);
            }

        DescribeCrossModuleFormErrors(document);
    }

    private static void DescribePersonalChatContractExamples(string path, OpenApiOperation operation)
    {
        var sample = path switch
        {
            "/api/me/whatsapp/chats" => """{"items":[],"page":1,"pageSize":50,"totalCount":0,"totalPages":0,"hasPrevious":false,"hasNext":false}""",
            "/api/me/whatsapp/chats/{linkId}/code" => """{"resendAfterSeconds":60}""",
            "/api/me/whatsapp/chats/{linkId}/link" =>
                """{"organizationId":"10000000-0000-4000-8000-000000000001","organizationName":"Acme","organizationStatus":"Active","link":"Linked","noticesUntilUtc":"2026-12-01T13:00:00Z","linkId":"10000000-0000-4000-8000-000000000002","displayNumber":"+54 9 11 5555 0100"}""",
            _ => null,
        };
        if (sample is null || operation.Responses?.TryGetValue(path.EndsWith("/code", StringComparison.Ordinal) ? "202" : "200", out var response) != true
            || response?.Content?.TryGetValue("application/json", out var media) != true || media is null) return;
        media.Examples ??= new Dictionary<string, IOpenApiExample>(StringComparer.Ordinal);
        media.Examples.TryAdd("e21.contract", new OpenApiExample { Value = JsonNode.Parse(sample) });
    }

    private static string AccessOf(string path) => path switch
    {
        // «Mi cuenta» en Empresa decide para la organización de la sesión.
        OwnAssistantPath => "business",
        _ when path.StartsWith("/api/me/", StringComparison.Ordinal) => "consumer",
        _ when path.StartsWith("/api/platform/", StringComparison.Ordinal) => "platform",
        _ => "business",
    };

    private static bool IsOwnPath(string path) => path.StartsWith("/api/organization/whatsapp/", StringComparison.Ordinal)
        || path.StartsWith("/api/platform/whatsapp/", StringComparison.Ordinal) || path.StartsWith("/api/me/whatsapp/", StringComparison.Ordinal);

    private static bool IsCreation(string path) => !path.EndsWith("/take", StringComparison.Ordinal) && !path.EndsWith("/transfer", StringComparison.Ordinal)
        && !path.EndsWith("/check", StringComparison.Ordinal) && !path.EndsWith("/cancel", StringComparison.Ordinal) && !path.EndsWith("/preview", StringComparison.Ordinal)
        && !path.EndsWith("/review", StringComparison.Ordinal) && (!IsAgentManagementPath(path) || path == AgentsPath);

    private static string? Permission(string path, HttpMethod method) => path switch
    {
        _ when path.StartsWith("/api/me/", StringComparison.Ordinal) => null,
        MemberAssistantPath => Permissions.Users.Manage,
        // La configuración de WhatsApp (B18): la de Plataforma con su permiso de configuración; la de la organización, con los suyos.
        "/api/platform/whatsapp/settings" => PlatformPermissions.Settings.Manage,
        "/api/organization/whatsapp/settings" => method == HttpMethod.Get ? Permissions.Settings.Read : Permissions.Settings.Manage,
        // El contador del menú cuenta solo las bandejas que la persona puede ver; no declara un permiso único.
        "/api/organization/whatsapp/untaken" => null,
        _ when path.StartsWith("/api/platform/whatsapp/conversations", StringComparison.Ordinal)
            || path == "/api/platform/whatsapp/untaken"
            || path == "/api/platform/whatsapp/inbox-teams" => PlatformPermissions.WhatsApp.Attend,
        _ when path.StartsWith("/api/platform/", StringComparison.Ordinal) => PlatformPermissions.WhatsApp.Manage,
        _ when path.StartsWith("/api/organization/whatsapp/customers", StringComparison.Ordinal) => Permissions.WhatsApp.Customers,
        _ when path.StartsWith("/api/organization/whatsapp/internal", StringComparison.Ordinal) => Permissions.WhatsApp.Internal,
        _ when path.StartsWith("/api/organization/whatsapp/contacts", StringComparison.Ordinal) => Permissions.WhatsApp.Customers,
        _ when path.StartsWith("/api/organization/whatsapp/broadcasts", StringComparison.Ordinal) => Permissions.WhatsApp.Broadcasts,
        _ when path.StartsWith("/api/organization/whatsapp/phone-imports", StringComparison.Ordinal) => Permissions.Users.Invite,
        _ => Permissions.WhatsApp.Manage,
    };

    private static List<HttpContractError> Errors(string path, HttpMethod method)
    {
        var errors = new List<HttpContractError>();
        void Add(int status, string code, string? field = null) => errors.Add(new HttpContractError(status, code, field,
            Resources.GetString(code, CultureInfo.GetCultureInfo("es")) ?? code, Resources.GetString(code, CultureInfo.GetCultureInfo("en")) ?? code));
        if (AddNumberErrors(path, method, Add)) return errors;
        if (path.StartsWith("/api/me/whatsapp/chats/{linkId}/", StringComparison.Ordinal))
            Add(404, "WhatsApp.ChatLink.NotFound");
        if (path.EndsWith("/bot", StringComparison.Ordinal) && method == HttpMethod.Put)
        {
            Add(400, WhatsAppErrors.BotTooManyOptionsCode, "menu");
            Add(404, WhatsAppErrors.TeamNotFoundCode);
        }
        if (path.Contains("/teams", StringComparison.Ordinal))
        {
            if (path.Contains("{id}", StringComparison.Ordinal)) Add(404, WhatsAppErrors.TeamNotFoundCode);
            if (path != AgentAssignmentPath && (method == HttpMethod.Post || method == HttpMethod.Put))
                Add(409, WhatsAppErrors.TeamNameTakenCode, "name");
        }
        AddConversationErrors(path, Add);
        AddChatFileErrors(path, errors, Add);
        AddConversationFormErrors(path, method, errors, Add);
        AddSettingsAndContactErrors(path, method, errors, Add);
        if (path.Contains("/templates", StringComparison.Ordinal) && !path.Contains("/conversations/", StringComparison.Ordinal))
        {
            if (path.Contains("{id}", StringComparison.Ordinal)) Add(404, WhatsAppErrors.TemplateNotFoundCode);
            if (method == HttpMethod.Post)
            {
                Add(409, WhatsAppErrors.TemplateNameTakenCode, "name");
                Add(409, WhatsAppErrors.TemplateNumberRequiredCode);
                Add(503, WhatsAppErrors.NumberMetaRejectedCode);
            }
        }
        AddBroadcastAndImportErrors(path, method, errors, Add);
        AddAssistantConsentErrors(path, method, errors, Add);
        return errors;
    }

    private static bool AddNumberErrors(string path, HttpMethod method, Action<int, string, string?> add)
    {
        var connect = method == HttpMethod.Post && (path.EndsWith("/numbers", StringComparison.Ordinal) || path.EndsWith("/whatsapp/number", StringComparison.Ordinal));
        if (connect)
        {
            add(409, WhatsAppErrors.NumberAlreadyConnectedCode, null);
            add(409, WhatsAppErrors.WabaAlreadyConnectedCode, null);
            add(409, WhatsAppErrors.NumberReconnectMismatchCode, null);
            add(409, WhatsAppErrors.NumberTwoStepVerificationCode, null);
            add(409, WhatsAppErrors.NumberSelectionExpiredCode, null);
            add(400, WhatsAppErrors.NumberSignupExpiredCode, "code");
            add(400, WhatsAppErrors.NumberSelectionInvalidCode, "selectionToken");
            add(503, WhatsAppErrors.NumberMetaRejectedCode, null);
            return true;
        }
        if (path.Contains("/numbers/{id}", StringComparison.Ordinal) || path.EndsWith("/number/check", StringComparison.Ordinal)
            || path.EndsWith("/whatsapp/number", StringComparison.Ordinal) && method == HttpMethod.Put)
            add(404, WhatsAppErrors.NumberNotFoundCode, null);
        if (path.EndsWith("/check", StringComparison.Ordinal)) add(503, WhatsAppErrors.NumberMetaRejectedCode, null);
        return false;
    }

    private static void AddConversationErrors(string path, Action<int, string, string?> add)
    {
        if (!path.Contains("/conversations/{id}", StringComparison.Ordinal)) return;
        if (!path.Contains(ChatFilePath, StringComparison.Ordinal))
            add(404, path.StartsWith("/api/me/", StringComparison.Ordinal) ? WhatsAppErrors.LinkNotFoundCode : WhatsAppErrors.ConversationNotFoundCode, null);
        if (path.EndsWith("/take", StringComparison.Ordinal) || path.EndsWith("/messages", StringComparison.Ordinal) || path.EndsWith("/templates", StringComparison.Ordinal))
        {
            add(409, WhatsAppErrors.ConversationTakenByOtherCode, null);
            add(409, WhatsAppErrors.ConversationReadOnlyCode, null);
        }
        if (path.EndsWith("/messages", StringComparison.Ordinal))
        {
            add(409, WhatsAppErrors.ConversationWindowClosedCode, null);
            add(409, WhatsAppErrors.ConversationReconnectRequiredCode, null);
        }
        if (path.EndsWith("/messages", StringComparison.Ordinal) || path.EndsWith("/templates", StringComparison.Ordinal))
            add(409, WhatsAppErrors.ConversationPaymentRequiredCode, null);
        if (path.EndsWith("/templates", StringComparison.Ordinal))
        {
            add(409, WhatsAppErrors.TemplateNotApprovedCode, "templateId");
            add(409, WhatsAppErrors.ConversationReconnectRequiredCode, null);
            add(409, WhatsAppErrors.ConversationNumberRestrictedCode, null);
        }
        if (path.EndsWith("/transfer", StringComparison.Ordinal)) add(404, WhatsAppErrors.TeamNotFoundCode, null);
        if (path.EndsWith("/review", StringComparison.Ordinal)) add(409, WhatsAppErrors.MessageNotUncertainCode, null);
    }

    private static void AddSettingsAndContactErrors(string path, HttpMethod method, List<HttpContractError> errors, Action<int, string, string?> add)
    {
        if (path.EndsWith("/whatsapp/settings", StringComparison.Ordinal) && method == HttpMethod.Put)
        {
            errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
            errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict"));
            // El validador no conoce el máximo que fija la plataforma: el servicio lo compara al guardar.
            if (path.StartsWith("/api/organization/", StringComparison.Ordinal))
            {
                add(400, WhatsAppErrors.ChatRetentionOutOfRangeCode, "chatRetentionDays");
                add(400, WhatsAppErrors.FlowSessionHoursOutOfRangeCode, "flowSessionHours");
            }
            if (path.StartsWith("/api/platform/", StringComparison.Ordinal))
                add(400, WhatsAppErrors.CountriesWithoutRatesCode, "allowedCountries");
        }
        if (path.Contains("/contacts/{id}", StringComparison.Ordinal)) add(404, WhatsAppErrors.ContactNotFoundCode, null);
        if (path.EndsWith("/contacts/import", StringComparison.Ordinal) || path.EndsWith("/contacts/import/preview", StringComparison.Ordinal))
        {
            add(400, WhatsAppErrors.ImportInvalidFileCode, "file");
            add(400, WhatsAppErrors.ImportTooManyRowsCode, "file");
        }
    }

    private static void AddBroadcastAndImportErrors(string path, HttpMethod method, List<HttpContractError> errors, Action<int, string, string?> add)
    {
        if (path.Contains("/broadcasts", StringComparison.Ordinal))
        {
            if (path.Contains("{id}", StringComparison.Ordinal)) add(404, WhatsAppErrors.BroadcastNotFoundCode, null);
            if (path.EndsWith("/broadcasts", StringComparison.Ordinal) && method == HttpMethod.Post || path.EndsWith("/estimate", StringComparison.Ordinal))
            {
                add(400, WhatsAppErrors.BroadcastNoRecipientsCode, "audience");
                add(409, WhatsAppErrors.TemplateNotApprovedCode, "templateId");
                add(409, WhatsAppErrors.BroadcastTemplateWithoutUnsubscribeCode, "templateId");
                add(409, WhatsAppErrors.ConversationPaymentRequiredCode, null);
                add(409, WhatsAppErrors.ConversationReconnectRequiredCode, null);
                add(409, WhatsAppErrors.ConversationNumberRestrictedCode, null);
            }
            // Sin ninguna tarifa vigente no hay costo que mostrar ni confirmar: la estimación lo informa como null y crear responde 409.
            if (path.EndsWith("/broadcasts", StringComparison.Ordinal) && method == HttpMethod.Post) add(409, WhatsAppErrors.RatesUnavailableCode, null);
            if (path.EndsWith("/cancel", StringComparison.Ordinal)) add(409, WhatsAppErrors.BroadcastNotCancellableCode, null);
            var rescheduling = path.EndsWith("/reschedule", StringComparison.Ordinal);
            if (rescheduling || path.EndsWith("/broadcasts", StringComparison.Ordinal) && method == HttpMethod.Post)
                add(400, WhatsAppErrors.BroadcastInvalidWindowCode, "sendUntilUtc");
            if (rescheduling) add(409, WhatsAppErrors.BroadcastNoEligibleRecipientsCode, null);
            if (path.EndsWith("/resume", StringComparison.Ordinal)) add(409, WhatsAppErrors.BroadcastWindowExpiredCode, null);
            if (rescheduling || path.EndsWith("/resume", StringComparison.Ordinal))
            {
                add(409, WhatsAppErrors.BroadcastNotPausedCode, null);
                add(409, WhatsAppErrors.TemplateNotApprovedCode, null);
                add(409, WhatsAppErrors.BroadcastTemplateWithoutUnsubscribeCode, null);
                add(409, WhatsAppErrors.ConversationPaymentRequiredCode, null);
                add(409, WhatsAppErrors.ConversationReconnectRequiredCode, null);
                add(409, WhatsAppErrors.ConversationNumberRestrictedCode, null);
            }
        }
        if (path.EndsWith("/phone-imports", StringComparison.Ordinal) && method == HttpMethod.Post)
        {
            add(400, WhatsAppErrors.PhoneImportConsentRequiredCode, "consentConfirmed");
            add(400, WhatsAppErrors.PhoneImportTooManyInvitationsCode, null);
            add(429, WhatsAppErrors.PhoneImportDailyLimitCode, null);
            errors.Add(HttpContractDocumentation.CoreError(503, InvitationErrors.ChannelUnavailableCode));
        }
    }

    /// <summary>
    /// Money se serializa como importe decimal y código ISO (MoneyJsonConverter); se publica esa forma, como AssistantMoney, para
    /// que el front no lo reciba como unknown.
    /// </summary>
    private static void DescribeMoney(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (!schemas.TryGetValue("Money", out var value) || value is not OpenApiSchema money) return;
        money.Type = JsonSchemaType.Object;
        money.AdditionalPropertiesAllowed = false;
        money.Required = new HashSet<string>(StringComparer.Ordinal) { "amount", "currency" };
        money.Properties = new Dictionary<string, IOpenApiSchema>
        {
            ["amount"] = new OpenApiSchema { Type = JsonSchemaType.Number, Format = "decimal" },
            ["currency"] = new OpenApiSchema { Type = JsonSchemaType.String, Pattern = "^[A-Z]{3}$", MinLength = 3, MaxLength = 3 },
        };
    }

    private static string? Description(string path) => path switch
    {
        _ when path.EndsWith("/forms", StringComparison.Ordinal) =>
            "Formularios publicados para mandar desde una bandeja de la organización (E14, §5). En el GET, available: false sin reason esconde el botón y con reason lo deja apagado; en el POST (202, Idempotency-Key), text en null usa el mensaje por defecto en el idioma del destinatario.",
        _ when path.EndsWith("/review", StringComparison.Ordinal) =>
            "Marca como revisado un mensaje «Sin confirmar» (ADR 0066), sin cuerpo y sin Idempotency-Key: no crea ni envía. 200 con el mensaje, que suma reviewedByName y reviewedAtUtc; revisar dos veces devuelve la primera revisión. Otro chat, otra organización o un mensaje que no es de ese chat: 404. Si no está «Sin confirmar»: 409 WhatsApp.Message.NotUncertain.",
        "/api/platform/whatsapp/settings" =>
            "Configuración de WhatsApp de la plataforma (270 y 272): allowedCountries (al menos uno, de los países habilitados, sin repetir), chatRetentionDays, maxOrganizationChatRetentionDays y maxFlowSessionHours (opcional en el PUT, 0060), con version en el PUT y el 409 de siempre. Un valor fuera de su mínimo o su máximo es el 400 de validación en su campo.",
        "/api/organization/whatsapp/settings" =>
            "Configuración de WhatsApp de la organización (270 y 272): chatRetentionDays y flowSessionHours (opcional en el PUT, 0060), de 1 al máximo de la plataforma, con version en el PUT y el 409 de siempre. Un valor por encima del máximo que fija la plataforma al guardar da 400 WhatsApp.Settings.ChatRetentionOutOfRange o WhatsApp.Settings.FlowSessionHoursOutOfRange en su campo.",
        _ when path.EndsWith("/conversations/{id}", StringComparison.Ordinal) && !path.StartsWith("/api/me/", StringComparison.Ordinal) =>
            "Cada mensaje: status suma Uncertain («Sin confirmar», ADR 0066), derivado de la cola mientras Meta no avise otra cosa; failureReason es el texto del motivo guardado (uno de los códigos WhatsApp.Send.*); reviewedByName y reviewedAtUtc dicen quién lo revisó y cuándo; sentFromPhone marca lo que la organización mandó desde la app del celular, en coexistencia; form trae la tarjeta de un formulario enviado o recibido (E14).",
        _ when path.Contains("/broadcasts/{id}", StringComparison.Ordinal) =>
            "Un destinatario suma Uncertain («Sin confirmar», decisión 255): no cuenta como enviado ni como «No llegó», sin revisión.",
        _ => null,
    };

    private static void Append(OpenApiOperation operation, string? text)
    {
        if (text is null) return;
        operation.Description = string.IsNullOrEmpty(operation.Description) ? text : operation.Description + " " + text;
    }

    /// <summary>«Sin confirmar» (ADR 0066 y decisión 255) y los motivos de lo que no salió.</summary>
    private static void DescribeUncertain(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (Property(schemas, "WhatsAppChatMessageResponse", "failureReason") is { } reason)
            reason.Description = "El texto del motivo de «No se pudo enviar», en la cultura pedida. El código guardado es uno de: "
                + string.Join(", ", WhatsAppSendFailures.All) + ".";
        if (Property(schemas, "WhatsAppChatMessageResponse", "reviewedByName") is { } reviewer)
            reviewer.Description = "Quién marcó como revisado el mensaje «Sin confirmar»; null sin revisión.";
        if (Property(schemas, "WhatsAppChatMessageResponse", "reviewedAtUtc") is { } reviewed)
            reviewed.Description = "Cuándo se marcó como revisado; null sin revisión.";
        if (Property(schemas, "WhatsAppChatMessageResponse", "sentFromPhone") is { } phone)
            phone.Description = "true en un mensaje saliente que la organización mandó desde la app WhatsApp Business del celular, en coexistencia; "
                + "false en los demás. Un saliente sin author y sin sentFromPhone es la respuesta del bot. Puede faltar en una versión anterior: se lee como false.";
    }

    /// <summary>Las cotas de la configuración de WhatsApp (B18 y E14, 270), como valores del contrato.</summary>
    private static void DescribeSettings(IDictionary<string, IOpenApiSchema> schemas)
    {
        static string Number(int value) => Convert.ToString(value, CultureInfo.InvariantCulture);
        foreach (var (schema, property) in new[]
        {
            ("UpdatePlatformWhatsAppSettingsHttpRequest", "chatRetentionDays"), ("UpdatePlatformWhatsAppSettingsHttpRequest", "maxOrganizationChatRetentionDays"),
            ("UpdateWhatsAppOrganizationSettingsHttpRequest", "chatRetentionDays"),
        })
            if (Property(schemas, schema, property) is { } range)
            {
                range.Minimum = Number(WhatsAppSettingsLimits.MinChatRetentionDays);
                range.Maximum = Number(WhatsAppSettingsLimits.MaxChatRetentionDays);
            }
        foreach (var (schema, property) in new[]
        {
            ("UpdatePlatformWhatsAppSettingsHttpRequest", "maxFlowSessionHours"),
            ("UpdateWhatsAppOrganizationSettingsHttpRequest", "flowSessionHours"),
        })
            if (Property(schemas, schema, property) is { } flowRange)
            {
                flowRange.Minimum = Number(WhatsAppSettingsLimits.MinFlowSessionHours);
                flowRange.Maximum = Number(WhatsAppSettingsLimits.MaxFlowSessionHours);
            }
        if (Property(schemas, "UpdatePlatformWhatsAppSettingsHttpRequest", "allowedCountries") is { } countries)
        {
            countries.MinItems = 1;
            countries.UniqueItems = true;
            countries.Description = "Los países que reciben códigos: al menos uno, de los habilitados en los datos de referencia, sin repetir.";
        }
        if (Property(schemas, "UpdateWhatsAppOrganizationSettingsHttpRequest", "chatRetentionDays") is { } organization)
            organization.Description = "De 1 al máximo que deja la plataforma (maxOrganizationChatRetentionDays).";
        if (Property(schemas, "WhatsAppOrganizationSettingsResponse", "maxOrganizationChatRetentionDays") is { } maximum)
            maximum.Description = "El máximo que fija la plataforma para el plazo de los chats de una organización; solo lectura.";
        if (Property(schemas, "UpdateWhatsAppOrganizationSettingsHttpRequest", "flowSessionHours") is { } flowOrganization)
            flowOrganization.Description = "De 1 al máximo que deja la plataforma (maxFlowSessionHours); opcional al guardar (0060).";
        if (Property(schemas, "WhatsAppOrganizationSettingsResponse", "maxFlowSessionHours") is { } flowMaximum)
            flowMaximum.Description = "El máximo que fija la plataforma para contestar un formulario por WhatsApp; solo lectura.";
    }

    /// <summary>Una etiqueta como consulta o campo del archivo a importar tiene el mismo largo que las de un contacto.</summary>
    private static void LimitTags(OpenApiOperation operation)
    {
        foreach (var parameter in operation.Parameters ?? [])
            if (string.Equals(parameter.Name, "tag", StringComparison.OrdinalIgnoreCase) && parameter.Schema is OpenApiSchema schema)
                schema.MaxLength = WhatsAppTextLimits.Tag;
        foreach (var content in operation.RequestBody?.Content?.Values ?? [])
            if (content.Schema is OpenApiSchema form && form.Properties is { } properties)
                foreach (var (name, property) in properties)
                    if (string.Equals(name, "tag", StringComparison.OrdinalIgnoreCase) && property is OpenApiSchema tag) tag.MaxLength = WhatsAppTextLimits.Tag;
    }

    private static OpenApiSchema? Property(IDictionary<string, IOpenApiSchema> schemas, string schema, string property) =>
        schemas.TryGetValue(schema, out var value) && value is OpenApiSchema found && found.Properties?.TryGetValue(property, out var member) == true
            ? member as OpenApiSchema : null;
}
