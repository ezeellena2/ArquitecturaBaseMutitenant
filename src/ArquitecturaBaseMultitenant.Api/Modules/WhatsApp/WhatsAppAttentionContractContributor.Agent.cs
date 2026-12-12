using System.Globalization;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

internal sealed partial class WhatsAppAttentionContractContributor
{
    private const string AgentPrefix = "/api/organization/whatsapp/";
    private const string AgentUnavailable = "Assistant.Agent.Unavailable";

    private static void DescribeConversationAgentSchemas(IDictionary<string, IOpenApiSchema> schemas)
    {
        if (Property(schemas, "TestWhatsAppAgentHttpRequest", "messages") is { } messages)
        {
            messages.MinItems = 1;
            messages.MaxItems = 5;
        }
        if (Property(schemas, "ConversationKnowledgeHours", "days") is { } days) days.MaxItems = 7;
        if (Property(schemas, "ConversationKnowledgeDay", "slots") is { } slots) slots.MaxItems = 4;
        if (Property(schemas, "ConversationKnowledgeSpecialDate", "slots") is { } special) special.MaxItems = 4;
        foreach (var (schema, field, limit) in new[]
        {
            (nameof(SaveWhatsAppAgentHttpRequest), "cases", ConversationAgentContractLimits.MaxCases + 1),
            (nameof(ConversationAgentResponse), "cases", ConversationAgentContractLimits.MaxCases + 1),
            (nameof(ConversationAgentInboxLimits), "allowedActions", Enum.GetValues<ConversationActionKind>().Length),
            (nameof(ConversationAgentKnowledge), "faq", ConversationAgentContractLimits.MaxFaq),
            (nameof(ConversationKnowledgeHours), "specialDates", ConversationAgentContractLimits.MaxSpecialDates),
            (nameof(ConversationCaseAction), "buttons", ConversationAgentContractLimits.MaxButtons),
            (nameof(WhatsAppAssistantActionResponse), "used", ConversationAgentContractLimits.MaxUsedFields),
            (nameof(WhatsAppConversationResponse), "suggestions", StructuredRecordSuggestionLimits.PerRecord),
            (nameof(WhatsAppFormSuggestionResponse), "prefill", WhatsAppFeature.MaxFlowQuestions),
            (nameof(SendWhatsAppSuggestionHttpRequest), "fieldIds", WhatsAppFeature.MaxFlowQuestions),
        })
            if (Property(schemas, schema, field) is { } property) property.MaxItems = limit;
    }

    private bool DescribeAgentRoute(OpenApiDocument document, string path, HttpMethod method, OpenApiOperation operation)
    {
        if (!path.StartsWith(AgentPrefix, StringComparison.Ordinal)) return false;
        var route = path[AgentPrefix.Length..];
        var management = IsAgentManagementPath(path) || path == AgentAssignmentPath;
        var settings = management || route is "assistant/agent/form-options" or "attention";
        var topics = route == "unanswered-topics" || route.StartsWith("unanswered-topics/", StringComparison.Ordinal);
        var assistants = route.EndsWith("/assistant-mode", StringComparison.Ordinal);
        var actions = route.EndsWith("/actions/{actionId}", StringComparison.Ordinal);
        var suggestions = route.Contains("/suggestions/{suggestionId}/", StringComparison.Ordinal);
        var conversation = assistants || actions || suggestions || route.EndsWith("/pin", StringComparison.Ordinal)
            || route.EndsWith("/resolve", StringComparison.Ordinal);
        if (!settings && !topics && !conversation) return false;

        var managed = settings || topics || assistants;
        var permission = Permission(path, method);
        var required = new JsonArray(JsonValue.Create(permission));
        if (assistants) required.Add(JsonValue.Create(Permissions.WhatsApp.Manage));
        var errors = new List<HttpContractError>();
        foreach (var (status, code) in new[] { (401, "Http.Unauthorized"), (403, "Http.Forbidden"), (404, "Http.NotFound"), (500, "General.Unexpected") })
            errors.Add(HttpContractDocumentation.CoreError(status, code));
        if (operation.Responses?.ContainsKey("501") == true)
            errors.Add(HttpContractDocumentation.CoreError(501, ContractErrors.NotImplementedCode));
        if (operation.Responses?.ContainsKey("400") == true)
            errors.Add(HttpContractDocumentation.CoreError(400, "Validation.Failed"));
        if (operation.Responses?.ContainsKey("409") == true)
            errors.Add(HttpContractDocumentation.CoreError(409, "General.ConcurrencyConflict", "version"));
        if (operation.Responses?.ContainsKey("503") == true)
            errors.Add(new HttpContractError(503, AgentUnavailable, null,
                "El asistente no está disponible: se agotó el tope de IA del mes o no hay un modelo habilitado.",
                "The assistant isn't available: the monthly AI limit was reached or no model is enabled."));
        if (path == AgentsPath + "/{id}" && method == HttpMethod.Put)
        {
            errors.Add(new HttpContractError(400, "Assistant.Agent.Invalid", "cases.{i}",
                "Revisá este dato del asistente.", "Check this assistant setting."));
            errors.Add(new HttpContractError(400, "Assistant.Knowledge.Invalid", "knowledge",
                "Revisá este dato de la información del negocio.", "Check this business information field."));
        }
        if (path == AgentsPath + "/{id}/test")
        {
            errors.Add(HttpContractDocumentation.CoreError(403, AccessErrors.WrongCode));
            errors.Add(new HttpContractError(400, "Assistant.Agent.Invalid", "messages",
                "Revisá este dato del asistente.", "Check this assistant setting."));
            errors.Add(new HttpContractError(429, "Assistant.Limit.DailyReached", null,
                "Ya usaste tus consultas de hoy en esta organización.", "You've used today's queries in this organization."));
            errors.Add(new HttpContractError(429, "Assistant.Limit.MonthlyReached", null,
                "La organización llegó al tope de uso del asistente de este mes.", "The organization reached its assistant usage limit this month."));
            errors.Add(new HttpContractError(503, "Assistant.Provider.Unavailable", null,
                "El asistente no está disponible en este momento.", "The assistant is currently unavailable."));
        }
        if (topics && method == HttpMethod.Post) Add(404, "WhatsApp.UnansweredTopic.NotFound");
        if (actions) Add(404, "WhatsApp.AssistantAction.NotFound");
        if (suggestions)
        {
            Add(409, "WhatsApp.Suggestion.AlreadyHandled");
            Add(409, WhatsAppErrors.SuggestionConversationChangedCode);
            Add(409, WhatsAppErrors.SuggestionVersionChangedCode);
        }

        if (management) AddAgentManagementErrors(path, method, Add);

        var send = suggestions && route.EndsWith("/send", StringComparison.Ordinal);
        if (send) Add(400, WhatsAppErrors.SuggestionInvalidSelectionCode);
        var createsAgent = path == AgentsPath && method == HttpMethod.Post;
        HttpContractDocumentation.Describe(document, path, method, AgentDescription(route), errors, idempotent: send || createsAgent,
            authenticated: true, examples: WhatsAppAgentContractExamples.Request(route, method));
        if ((topics || management) && method == HttpMethod.Get) HttpContractDocumentation.CamelCaseQueryParameters(operation);
        if (route == "assistant/agent/form-options") DescribeFormOptionsPagination(operation);
        operation.Extensions ??= new Dictionary<string, IOpenApiExtension>();
        operation.Extensions["x-access"] = new JsonNodeExtension(JsonValue.Create("business")!);
        operation.Extensions["x-permissions"] = new JsonNodeExtension(required);
        operation.Extensions["x-module-gate"] = new JsonNodeExtension(JsonValue.Create(managed
            ? "feature:whatsapp+assistant" : "feature:" + WhatsAppFeature.Key)!);
        if (path == AgentsPath + "/{id}/test")
            operation.Extensions["x-inbox-permission"] = new JsonNodeExtension(JsonValue.Create("body.inbox")!);
        if (send || createsAgent)
            operation.Extensions["x-idempotency-mode"] = new JsonNodeExtension(
                JsonValue.Create(createsAgent ? "DurableReference" : "BufferedJson")!);
        WhatsAppAgentContractExamples.Response(route, method, operation);
        return true;

        void Add(int status, string code, string? field = null) => errors.Add(new HttpContractError(status, code, field,
            AgentErrorText(code, CultureInfo.GetCultureInfo("es")), AgentErrorText(code, CultureInfo.GetCultureInfo("en"))));
    }

    private string AgentErrorText(string code, CultureInfo culture) =>
        Resources.GetString(code, culture) ?? errorTextSources.Select(source => source.Find(code, culture))
            .FirstOrDefault(text => text is not null) ?? code;

    private static void DescribeFormOptionsPagination(OpenApiOperation operation)
    {
        foreach (var parameter in operation.Parameters?.OfType<OpenApiParameter>() ?? [])
        {
            if (parameter.Schema is not OpenApiSchema schema) continue;
            switch (parameter.Name)
            {
                case "page":
                    schema.Default = JsonValue.Create(PagedRequest.DefaultPage);
                    schema.Minimum = "1";
                    schema.Maximum = VersionWireFormatter.Format(PagedRequest.MaxPage);
                    break;
                case "pageSize":
                    schema.Default = JsonValue.Create(PagedRequest.DefaultPageSize);
                    schema.Enum = [.. PagedRequest.AllowedPageSizes.Select(size => (JsonNode)JsonValue.Create(size)!)];
                    break;
                case "search":
                    schema.MaxLength = PagedRequest.MaxSearchLength;
                    break;
            }
        }
    }

    private static string AgentDescription(string route) => route switch
    {
        "assistant/agents" => "Lista los asistentes y crea uno a partir de la configuración del principal.",
        "assistant/agents/filter-counts" => "Devuelve los conteos por estado para la búsqueda actual.",
        "assistant/agents/{id}" => "Configura el perfil, los casos, la información y los topes del asistente elegido.",
        "assistant/agents/{id}/test" => "Prueba una ráfaga sin enviar mensajes. Además del permiso de gestión, pide poder atender la bandeja elegida.",
        "assistant/agents/{id}/deactivation" => "Da de baja el asistente y conserva las asignaciones de sus equipos.",
        "assistant/agents/{id}/reactivation" => "Reactiva el asistente para sus siguientes conversaciones.",
        "teams/{id}/assistant" => "Asigna un asistente de la organización a un equipo.",
        "assistant/agent/form-options" => "Lista las opciones de formularios publicados y ofrecibles que se pueden elegir al editar un caso.",
        "attention" => "Configura cómo atienden y cuándo vuelven al modo inicial las bandejas de la organización.",
        _ when route.StartsWith("unanswered-topics", StringComparison.Ordinal) => "Revisa o descarta temas de preguntas que quedaron sin respuesta.",
        _ => "Actúa sobre una conversación de la bandeja actual de la organización.",
    };
}
