using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms;

internal static class FormSuggestionsContractExamples
{
    private const string Page = """{"items":[],"page":1,"pageSize":50,"totalCount":0,"totalPages":0,"hasPrevious":false,"hasNext":false}""";
    private const string Suggestions =
        """{"revision":0,"suggestions":[],"source":{"name":"Visita","appOnly":false,"questions":[],"selectedOptions":[]},"selectedDestinations":[]}""";
    private const string Counts = """{"pending":{"topics":0,"questions":0},"unreviewed":{"topics":0,"questions":0},"open":{"topics":0,"questions":0},"dismissed":{"topics":0,"questions":0}}""";

    internal static IReadOnlyDictionary<string, JsonNode>? Request(string path, HttpMethod method)
    {
        var example = path switch
        {
            _ when method == HttpMethod.Put => """{"revision":0,"suggestions":[]}""",
            _ when path.EndsWith("/proposals", StringComparison.Ordinal) => """{"text":"Pedí aprobación para revisiones con urgencia."}""",
            _ when method == HttpMethod.Post => """{"version":1}""",
            _ => null,
        };
        return example is null ? null : new Dictionary<string, JsonNode> { ["e23.contract"] = JsonNode.Parse(example)! };
    }

    internal static void Response(string path, HttpMethod method, OpenApiOperation operation)
    {
        var example = path switch
        {
            _ when method == HttpMethod.Put => """{"revision":1}""",
            _ when path.EndsWith("/proposals", StringComparison.Ordinal) => """
                {"rule":{"event":"Received","conditions":[],
                  "actions":[{"kind":"RequestApproval","roleId":"10000000-0000-4000-8000-000000000002","rejectReasonRequired":true}]}}
                """,
            _ when method == HttpMethod.Post => """{"version":2}""",
            _ when path.EndsWith("/filter-counts", StringComparison.Ordinal) => Counts,
            _ when path.EndsWith("/questions", StringComparison.Ordinal) => """{"questions":[]}""",
            _ when path.EndsWith("/suggestions", StringComparison.Ordinal) || path.EndsWith("/{revision}", StringComparison.Ordinal) => Suggestions,
            _ => Page,
        };
        HttpContractDocumentation.AddJsonResponseExample(operation, "200", "e23.contract", example);
    }
}
