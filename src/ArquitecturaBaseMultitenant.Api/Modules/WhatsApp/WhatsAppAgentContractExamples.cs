using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

internal static class WhatsAppAgentContractExamples
{
    private const string Limits = """{"customers":{"maxReplyLength":400,"repliesPerDay":20,"formOffersPerDay":2,"reofferDeclinedAfterDays":null},"internal":{"maxReplyLength":400,"repliesPerDay":20,"formOffersPerDay":2,"reofferDeclinedAfterDays":null}}""";
    private const string Attention = """{"customers":{"mode":"Assistant","returnRule":"Idle","idleMinutes":30,"version":1},"internal":{"mode":"Person","returnRule":"Never","idleMinutes":null,"version":1}}""";
    private const string TopicList = """{"items":[],"page":1,"pageSize":50,"totalCount":0,"totalPages":0,"hasPrevious":false,"hasNext":false}""";
    private const string TopicCounts = """{"pending":{"topics":0,"questions":0},"unreviewed":{"topics":0,"questions":0},"open":{"topics":0,"questions":0},"dismissed":{"topics":0,"questions":0}}""";
    private const string Version = """{"version":2}""";

    private const string AgentId = "00000000-0000-4000-8000-000000002401";
    private const string AgentDetail = "{\"id\":\"" + AgentId + "\",\"name\":\"Delta\",\"isPrimary\":true,\"isActive\":true,\"profile\":null,\"cases\":[],\"limits\":" + Limits
        + ""","version":1,"knowledge":null,"knowledgeVersion":null,"conversationQuota":null,"maximums":{"maxReplyLength":600,"maxRepliesPerDay":30,"maxFormOffersPerDay":50}}""";

    internal static IReadOnlyDictionary<string, JsonNode>? Request(string route, HttpMethod method)
    {
        var content = route switch
        {
            "assistant/agents" when method == HttpMethod.Post => """{"name":"Delta Ventas"}""",
            "assistant/agents/{id}" when method == HttpMethod.Put =>
                """{"profile":null,"cases":[],"limits":""" + Limits + ""","version":1,"knowledge":null,"knowledgeVersion":null}""",
            "assistant/agents/{id}/test" => """{"messages":["¿Cuándo abren hoy?"],"inbox":"Customers"}""",
            "assistant/agents/{id}/deactivation" or "assistant/agents/{id}/reactivation" => """{"version":1}""",
            "teams/{id}/assistant" => """{"assistantId":null,"version":1}""",
            "attention" when method == HttpMethod.Put => Attention,
            _ when route.Contains("/suggestions/{suggestionId}/send", StringComparison.Ordinal) => """{"fieldIds":[]}""",
            _ when route.EndsWith("/assistant-mode", StringComparison.Ordinal)
                || route.EndsWith("/pin", StringComparison.Ordinal) => """{"pinned":true,"version":1}""",
            _ when route.EndsWith("/resolve", StringComparison.Ordinal)
                || route.StartsWith("unanswered-topics/", StringComparison.Ordinal) && method == HttpMethod.Post => """{"version":1}""",
            _ => null,
        };
        return content is null ? null : new Dictionary<string, JsonNode>(StringComparer.Ordinal) { [ExampleName(route)] = JsonNode.Parse(content)! };
    }

    internal static void Response(string route, HttpMethod method, OpenApiOperation operation)
    {
        var content = route switch
        {
            "assistant/agents" when method == HttpMethod.Post => AgentDetail
                .Replace("\"Delta\"", "\"Delta Ventas\"", StringComparison.Ordinal)
                .Replace("\"isPrimary\":true", "\"isPrimary\":false", StringComparison.Ordinal),
            "assistant/agents" => """{"items":[],"page":1,"pageSize":20,"totalCount":0,"totalPages":0,"hasPrevious":false,"hasNext":false}""",
            "assistant/agents/filter-counts" => """{"all":3,"active":2,"inactive":1}""",
            "assistant/agents/{id}" when method == HttpMethod.Get => AgentDetail,
            "assistant/agents/{id}" => """{"version":2,"knowledgeVersion":1}""",
            "assistant/agents/{id}/test" => """{"actions":[{"caseId":null,"why":null,"used":null,"preview":{"kind":"ExactReply","text":"De lunes a viernes.","buttons":null,"form":null}}]}""",
            "assistant/agent/form-options" => """{"items":[{"id":"019b1d8c-c6c2-7000-8000-000000000001","name":"Pedido de service","audience":"Customers"}],"page":1,"pageSize":10,"totalCount":1,"totalPages":1,"hasPrevious":false,"hasNext":false}""",
            "attention" => Attention,
            "unanswered-topics" => TopicList,
            "unanswered-topics/filter-counts" => TopicCounts,
            _ when route.EndsWith("/actions/{actionId}", StringComparison.Ordinal) =>
                """{"caseName":"Horarios","kind":"ExactReply","why":"Preguntó cuándo abre el negocio.","used":[],"text":"De lunes a viernes.","createdAtUtc":"2026-12-12T12:00:00Z"}""",
            _ when !route.Contains("/suggestions/", StringComparison.Ordinal) => Version,
            _ => null,
        };
        if (content is not null)
            HttpContractDocumentation.AddJsonResponseExample(operation, route == "assistant/agents" && method == HttpMethod.Post ? "201" : "200",
                ExampleName(route), content);
    }

    private static string ExampleName(string route) => route.StartsWith("assistant/agents", StringComparison.Ordinal) || route == "teams/{id}/assistant"
        ? "e24.contract" : "e23.contract";
}
