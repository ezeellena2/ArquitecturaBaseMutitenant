using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant;

internal sealed partial class AssistantContractContributor
{
    private static Dictionary<string, JsonNode>? RequestExamples(string path, HttpMethod method)
    {
        if (method == HttpMethod.Get || method == HttpMethod.Delete) return null;
        var body = path.EndsWith("/applied", StringComparison.Ordinal) && IsProposal(path) ? "{\"version\":2}"
            : path.EndsWith("/notice", StringComparison.Ordinal) ? "{\"noticeVersion\":\"2026-10-08\"}"
            : path.EndsWith("/messages", StringComparison.Ordinal) ? "{\"text\":\"¿Cuántas personas hay?\",\"attachmentIds\":[],\"conversationVersion\":1}"
            : path.Contains("/feedback", StringComparison.Ordinal) ? "{\"rating\":\"up\",\"version\":1}"
            : path.Contains("/quick/", StringComparison.Ordinal) ? "{}"
            : path.EndsWith("/policy", StringComparison.Ordinal) ? "{\"allowOwnKey\":false,\"version\":0,\"reason\":\"Política revisada\"}"
            : path.Contains("/models", StringComparison.Ordinal) ? "{\"name\":\"Modelo de ejemplo\",\"provider\":\"Anthropic\",\"providerModelId\":\"model-contract-example\",\"inputPricePerMillion\":{\"amount\":3},\"outputPricePerMillion\":{\"amount\":15},\"isActive\":true" + (method == HttpMethod.Put ? ",\"version\":1}" : "}")
            : path.EndsWith("/settings", StringComparison.Ordinal) ? path.StartsWith("/api/platform/", StringComparison.Ordinal)
                ? "{\"defaultModelId\":\"10000000-0000-0000-0000-000000000001\",\"allowedModelIds\":[\"10000000-0000-0000-0000-000000000001\"],\"effort\":\"medium\",\"dailyMessageLimit\":50,\"monthlyOrganizationBudget\":{\"amount\":20},\"monthlyPersonalBudget\":{\"amount\":50},\"personalEnabled\":false,\"retentionDays\":30,\"keyAction\":\"keep\",\"version\":1}"
                : "{\"mode\":\"PlatformKey\",\"modelId\":\"10000000-0000-0000-0000-000000000001\",\"effort\":\"medium\",\"keyAction\":\"keep\",\"version\":1}"
            : method == HttpMethod.Put ? "{\"title\":\"Personas activas\",\"isSaved\":true,\"version\":1}" : "{}";
        var example = JsonNode.Parse(body)!;
        foreach (var field in new[] { "inputPricePerMillion", "outputPricePerMillion", "monthlyOrganizationBudget", "monthlyPersonalBudget" })
            if (example[field] is JsonObject money) money["currency"] = AssistantContractPolicy.BillingCurrency;
        if (path.Contains("/models", StringComparison.Ordinal))
        {
            example["technical"] = TechnicalExample();
            var english = example.DeepClone();
            english["name"] = "Example model";
            return new Dictionary<string, JsonNode> { ["request.es"] = example, ["request.en"] = english };
        }
        return new Dictionary<string, JsonNode> { ["request"] = example };
    }

    private static void AddSuccessExample(IOpenApiResponse response, string path, HttpMethod method, OpenApiDocument document)
    {
        foreach (var (_, media) in response.Content ?? new Dictionary<string, OpenApiMediaType>())
        {
            if (media.Schema is null) continue;
            media.Examples = new Dictionary<string, IOpenApiExample> { ["success"] = new OpenApiExample { Value = SuccessExample(media.Schema, document, path, method) } };
            if (method != HttpMethod.Get || media.Schema is not OpenApiSchemaReference reference) continue;
            if (reference.Reference.Id == "AssistantStateResponse" && path == "/api/organization/assistant")
            {
                foreach (var (name, fraction, status) in new[]
                {
                    ("monthlyZero", 0m, "WithinLimit"), ("monthlyBelowNear", 0.79m, "WithinLimit"),
                    ("monthlyNear", AssistantTechnicalLimits.BudgetNearFraction, "NearLimit"), ("monthlyReached", 1m, "LimitReached"),
                    ("monthlyOver", 1.2m, "LimitReached"),
                })
                {
                    foreach (var language in new[] { "es", "en" })
                    {
                        var state = media.Examples["success"].Value!.DeepClone().AsObject();
                        state["configured"] = true;
                        state["models"] = new JsonArray(new JsonObject
                        {
                            ["id"] = "10000000-0000-0000-0000-000000000001",
                            ["name"] = language == "es" ? "Modelo de ejemplo" : "Example model",
                        });
                        state["monthlyBudget"] = UsageMoney(10m);
                        state["usedCost"] = UsageMoney(fraction * 10m);
                        state["monthlyBudgetProgress"] = new JsonObject { ["fraction"] = fraction, ["status"] = status };
                        state["monthlyLimitReached"] = status == "LimitReached";
                        state["monthlyResetAtUtc"] = status == "LimitReached" ? "2026-11-01T00:00:00Z" : null;
                        media.Examples[name + "." + language] = new OpenApiExample
                        {
                            Description = language == "es"
                                ? $"Muestra contractual Business: presupuesto snapshot USD 10 y costo registrado de la misma financiación efectiva y mes civil; sin reservas ni suma de financiaciones. Fracción sin recorte; NearLimit desde {AssistantTechnicalLimits.BudgetNearPercent}% y LimitReached desde 1. State no garantiza admisión; consultas fijas disponibles."
                                : "Business contract sample: USD 10 budget snapshot and registered cost for the same effective funding and civil month; no reservations or combined funding. Uncapped fraction; NearLimit from 0.8 and LimitReached from 1. State does not guarantee admission; quick queries remain available.",
                            Value = state,
                        };
                    }
                }
            }
            if (reference.Reference.Id == "AssistantStateResponse" && path == "/api/me/assistant")
            {
                foreach (var language in new[] { "es", "en" })
                {
                    var state = media.Examples["success"].Value!.DeepClone().AsObject();
                    state["configured"] = true;
                    state["models"] = new JsonArray(new JsonObject
                    {
                        ["id"] = "10000000-0000-0000-0000-000000000001",
                        ["name"] = language == "es" ? "Modelo de ejemplo" : "Example model",
                    });
                    state["monthlyLimitReached"] = true;
                    state["monthlyResetAtUtc"] = "2026-11-01T00:00:00Z";
                    media.Examples["personalMonthlyReached." + language] = new OpenApiExample
                    {
                        Description = language == "es"
                            ? "Muestra contractual Personal con tope mensual global alcanzado: monthlyBudget/usedCost/monthlyBudgetProgress permanecen null por privacidad."
                            : "Personal contract sample with global monthly cap reached: monthlyBudget/usedCost/monthlyBudgetProgress stay null for privacy.",
                        Value = state,
                    };
                }
            }
            if (path == "/api/platform/assistant/models")
            {
                var legacy = media.Examples["success"].Value!.DeepClone();
                var model = legacy["items"]![0]!;
                model["technical"] = null; model["technicalRevision"] = null;
                model["providerModelId"] = "legacy-unknown";
                media.Examples["legacyIncomplete"] = new OpenApiExample
                {
                    Value = legacy,
                    Description = "Fila heredada sin referencia conocida: se conserva y debe completarse para resultar elegible."
                };
            }
            if (reference.Reference.Id == "OrganizationAssistantSettingsResponse")
            {
                var ownKey = media.Examples["success"].Value!.DeepClone().AsObject();
                ownKey["allowOwnKey"] = true;
                ownKey["ownKeyModels"] = new JsonArray(EligibleModelExample(document));
                media.Examples["ownKeyAllowed"] = new OpenApiExample { Value = ownKey };
                var empty = media.Examples["success"].Value!.DeepClone().AsObject();
                empty["mode"] = "OwnKey";
                empty["platformKeyModels"] = new JsonArray();
                empty["ownKeyModels"] = new JsonArray();
                media.Examples["noEligibleModels"] = new OpenApiExample
                {
                    Description = "Configuración OwnKey guardada con política posteriormente revocada y sin modelos PlatformKey elegibles; conserva el modelo guardado y permite configurar, sin fallback para admitir turnos.",
                    Value = empty,
                };
            }
            if (reference.Reference.Id == "AssistantConversationResponse")
            {
                var active = media.Examples["success"].Value!.DeepClone().AsObject();
                active["activeTurnId"] = "20000000-0000-0000-0000-000000000001";
                media.Examples["activeTurn"] = new OpenApiExample { Value = active };
            }
            if (reference.Reference.Id == "AssistantUsagePageResponse")
            {
                AddUsageExamples(media, document, path);
            }
        }
    }

    private static JsonNode? SuccessExample(IOpenApiSchema schema, OpenApiDocument document, string path, HttpMethod method)
    {
        var example = Example(schema, document, 0);
        if (method == HttpMethod.Post && path.EndsWith("/conversations", StringComparison.Ordinal) && example is JsonObject created)
            created["title"] = null;
        if (schema is OpenApiSchemaReference { Reference.Id: "OrganizationAssistantSettingsResponse" or "PlatformAssistantSettingsResponse" }
            && example is JsonObject settings && settings["hasKey"]?.GetValue<bool>() == false)
            settings["maskedKeySuffix"] = null;
        if (schema is OpenApiSchemaReference { Reference.Id: "OrganizationAssistantSettingsResponse" } && example is JsonObject organizationSettings)
        {
            organizationSettings["platformKeyModels"] = new JsonArray(EligibleModelExample(document));
            organizationSettings["ownKeyModels"] = new JsonArray();
        }
        if (path == "/api/platform/assistant/models" && method == HttpMethod.Get && example is JsonObject catalog)
            catalog["items"] = new JsonArray(EligibleModelExample(document));
        if (schema is OpenApiSchemaReference { Reference.Id: "AssistantConversationResponse" } && example is JsonObject conversation)
            conversation["activeTurnId"] = null;
        if (schema is OpenApiSchemaReference { Reference.Id: "AssistantStateResponse" } && example is JsonObject state)
        {
            state["monthlyBudgetProgress"] = null;
            state["monthlyResetAtUtc"] = null;
            state["dailyResetTimeZoneId"] = TimeZoneInfo.Utc.Id;
            state.Remove("audioRecording");
        }
        if (schema is OpenApiSchemaReference { Reference.Id: "AssistantReportResponse" } && example is JsonObject report)
            report.Remove("canExport");
        if (schema is OpenApiSchemaReference { Reference.Id: "AssistantUsagePageResponse" } && example is JsonObject)
        {
            return BusinessDayUsageExample(document);
        }
        if (schema is OpenApiSchemaReference { Reference.Id: "AssistantQuickResponse" } && example is JsonObject quick)
        {
            var user = Example(new OpenApiSchemaReference("AssistantMessageResponse", document), document, 0)!.AsObject();
            user["role"] = "user";
            user["text"] = "Consulta rápida";
            var assistant = Example(new OpenApiSchemaReference("AssistantMessageResponse", document), document, 0)!.AsObject();
            assistant["id"] = "10000000-0000-0000-0000-000000000002";
            assistant["text"] = "Resultado de la consulta";
            quick["messages"] = new JsonArray(user, assistant);
        }
        return example;
    }

    private static JsonObject TechnicalExample() => new()
    {
        ["supportsText"] = true,
        ["supportsTools"] = true,
        ["supportsImages"] = true,
        ["supportsPdf"] = true,
        ["supportsAdaptiveThinking"] = true,
        ["efforts"] = new JsonArray("low", "medium", "high"),
        ["maxInputTokens"] = 1000000,
        ["maxOutputTokens"] = 128000,
        ["cacheWrite5MinutesPricePerMillion"] = UsageMoney(2.5m),
        ["cacheWrite1HourPricePerMillion"] = UsageMoney(4m),
        ["cacheReadPricePerMillion"] = UsageMoney(.1m),
        ["longContext"] = null,
    };

    private static JsonObject EligibleModelExample(OpenApiDocument document)
    {
        var model = Example(new OpenApiSchemaReference("AssistantModelPriceResponse", document), document, 0)!.AsObject();
        model["isActive"] = true;
        model["technical"] = TechnicalExample();
        model["technicalRevision"] = "db-v1-" + new string('a', 64);
        return model;
    }

    private static JsonNode? Example(IOpenApiSchema schema, OpenApiDocument document, int depth)
    {
        if (depth > 12) return null;
        if (schema is OpenApiSchemaReference reference && document.Components?.Schemas?.TryGetValue(reference.Reference.Id!, out var actual) == true)
        {
            var value = Example(actual, document, depth + 1);
            if (reference.Reference.Id == "AssistantMessageResponse" && value is JsonObject message)
            { message["role"] = "assistant"; message["status"] = "Complete"; }
            return value;
        }
        if (schema.Type == JsonSchemaType.Null) return null;
        if (schema.Enum?.Count > 0) return schema.Enum[0]?.DeepClone();
        if (schema.OneOf?.Count > 0) return Example(schema.OneOf[0], document, depth + 1);
        if (schema.AnyOf?.Count > 0) return Example(schema.AnyOf[0], document, depth + 1);
        if (schema.Type?.HasFlag(JsonSchemaType.Object) == true || schema.Properties?.Count > 0)
        {
            var node = new JsonObject();
            foreach (var (key, property) in schema.Properties ?? new Dictionary<string, IOpenApiSchema>())
                if (property.WriteOnly != true) node[key] = key switch
                {
                    "currency" => JsonValue.Create(AssistantContractPolicy.BillingCurrency),
                    "month" => JsonValue.Create("2026-10"),
                    "dailyLimit" or "dailyMessageLimit" => JsonValue.Create(50),
                    "retentionDays" => JsonValue.Create(30),
                    "maxAttachmentBytes" => JsonValue.Create(AssistantTechnicalLimits.MaxAttachmentBytes),
                    "maxAttachments" => JsonValue.Create(AssistantTechnicalLimits.MaxAttachments),
                    "noticeVersion" => JsonValue.Create("2026-10-08"),
                    _ => Example(property, document, depth + 1),
                };
            return node;
        }
        if (schema.Type?.HasFlag(JsonSchemaType.Array) == true) return new JsonArray();
        if (schema.Type?.HasFlag(JsonSchemaType.Boolean) == true) return JsonValue.Create(false);
        if (schema.Type?.HasFlag(JsonSchemaType.Integer) == true || schema.Type?.HasFlag(JsonSchemaType.Number) == true) return JsonValue.Create(1);
        return JsonValue.Create(schema.Format == "uuid" ? "10000000-0000-0000-0000-000000000001" : schema.Format == "date-time" ? "2026-10-09T12:00:00Z" : schema.Format == "date" ? "2026-10-09" : "example");
    }
}
