using System.Reflection;
using ArquitecturaBaseMultitenant.Api.Tenancy;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>ADR 0074: toda escritura Business sale por una acción con adaptador o tiene una excepción explícita.</summary>
public sealed class CapabilityCoverageTests
{
    private static readonly StringComparer Routes = StringComparer.OrdinalIgnoreCase;

    [Fact]
    public void Every_business_write_has_a_mcp_writer_or_a_specific_reason_on_the_closed_list()
    {
        var business = AssistantActionDeclarationTests.BusinessWrites().ToHashSet(Routes);
        var actions = AssistantActionDeclarationTests.BusinessActionRoutes().ToHashSet(Routes);
        var covered = McpWriters();
        var exemptions = Exemptions();

        Assert.NotEmpty(covered);
        var httpOnlyRoutes = WhatsAppAttachmentRoutes().Concat(FormEntryRoutes()).Concat(FormWorkflowRoutes())
            .Concat(FormDocumentReviewRoutes()).Concat(AssistantChannelRoutes())
            // ADR 0069, D7. Una credencial consulta módulos. Solo la persona pide o cancela.
            .Append("POST api/organization/modules/{key}/requests")
            .Append("DELETE api/organization/modules/requests/{id}")
            .Append("POST api/me/data-export")
            .Append("DELETE api/organization/forms/catalogs/{id}/deletion")
            .Append("POST api/organization/whatsapp/broadcasts/{id}/reschedule").ToHashSet(Routes);
        Assert.All(httpOnlyRoutes, route => Assert.Contains(route, exemptions.Keys, Routes));
        Assert.True(exemptions.Keys.Except(httpOnlyRoutes, Routes).Count() <= 105,
            "The historical MCP exception list may only shrink.");
        Assert.All(covered, route =>
        {
            Assert.Contains(route, business);
            Assert.Contains(route, actions);
        });
        Assert.All(exemptions, entry => Assert.False(string.IsNullOrWhiteSpace(entry.Value)));
        Assert.Empty(exemptions.Keys.Intersect(covered, Routes));
        Assert.Empty(exemptions.Keys.Except(business, Routes));
        var gaps = business.Except(covered, Routes).Except(exemptions.Keys, Routes)
            .Except(ClosedStageNo501ContractTests.TemporaryPlaceholdersWithoutLeadingSlash(), Routes)
            .Order(Routes).ToArray();
        Assert.True(gaps.Length == 0, string.Join(Environment.NewLine, gaps));
    }

    internal static HashSet<string> McpWriters()
    {
        var api = typeof(AccessAttribute).Assembly;
        var writer = api.GetType("ArquitecturaBaseMultitenant.Api.Mcp.IMcpActionWriter", throwOnError: true)!;
        var routes = writer.GetProperty("SaveRoutes")!;
        return api.GetTypes().Where(type => !type.IsAbstract && writer.IsAssignableFrom(type))
            .SelectMany(type =>
            {
                var ctor = type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Single();
                var value = ctor.Invoke(new object?[ctor.GetParameters().Length]);
                return (IReadOnlyList<string>)routes.GetValue(value)!;
            }).ToHashSet(Routes);
    }

    private static HashSet<string> WhatsAppAttachmentRoutes()
    {
        var action = typeof(ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers.WhatsAppConversationsControllerBase)
            .GetMethod("SendAttachment")!;
        Assert.Contains(action.GetParameters(), parameter => parameter.GetCustomAttribute<Microsoft.AspNetCore.Mvc.FromFormAttribute>() is not null);
        Assert.Equal("multipart/form-data", Assert.Single(action.GetCustomAttribute<Microsoft.AspNetCore.Mvc.ConsumesAttribute>()!.ContentTypes));
        return new(Routes)
        {
            "POST api/organization/whatsapp/customers/conversations/{id}/attachments",
            "POST api/organization/whatsapp/internal/conversations/{id}/attachments",
        };
    }

    // E20: la carga multipart es interactiva y las consultas propias se identifican con el usuario de la sesión.
    private static IReadOnlyList<string> FormEntryRoutes() =>
    [
        "POST api/organization/forms/{id}/records",
        "POST api/organization/forms/{id}/own-records/search",
        "POST api/organization/forms/{id}/own-records/facets",
        "POST api/organization/forms/{id}/own-records/facet-options",
        "POST api/organization/forms/{id}/own-records/{recordid}/navigation",
    ];

    // E21: las definiciones son estructuras completas y el flujo de respuestas conserva a la persona que toma la decisión.
    private static IReadOnlyList<string> FormWorkflowRoutes() =>
    [
        "PUT api/organization/forms/{id}/rules",
        "PUT api/organization/forms/{id}/pdf-design",
        "POST api/organization/forms/{id}/pdf-design/preview",
        "POST api/organization/forms/{id}/records/{recordid}/decision",
        "POST api/organization/forms/{id}/records/{recordid}/corrections",
        "POST api/organization/forms/{id}/records/{recordid}/void",
        "POST api/organization/forms/{id}/own-records/{recordid}/corrections",
        "POST api/organization/forms/{id}/own-records/{recordid}/void",
        "POST api/organization/forms/{id}/records/{recordid}/executions/{executionid}/retry",
        "POST api/organization/forms/{id}/records/{recordid}/executions/{executionid}/recipients/{recipientid}/retry",
        "POST api/organization/forms/templates/{id}/use",
        "POST api/organization/forms/catalogs/{id}/approval",
    ];

    // E25: las consultas llevan filtros privados y las decisiones conservan a la persona de la bandeja o del chat.
    private static IReadOnlyList<string> FormDocumentReviewRoutes() =>
    [
        "POST api/organization/assistant/audio",
        "POST api/organization/forms/assistant-proposals",
        "POST api/organization/forms/catalogs/assistant-proposals",
        "POST api/organization/forms/documents/search",
        "POST api/organization/forms/documents/facets",
        "POST api/organization/forms/documents/options/senders",
        "PUT api/organization/forms/documents/{id}",
        "POST api/organization/forms/documents/{id}/reading",
        "POST api/organization/forms/documents/{id}/discard",
        "POST api/organization/forms/documents/{id}/reopen",
        "POST api/organization/forms/documents/{id}/record",
        "POST api/organization/forms/documents/{id}/form-proposal",
        "POST api/organization/forms/documents/{id}/form-drafts",
    ];

    private static IEnumerable<string> AssistantChannelRoutes()
    {
        yield return "POST api/organization/whatsapp/assistant/agents/{id}/test";
        yield return "POST api/organization/whatsapp/assistant/agents/{id}/reactivation";
        yield return "POST api/organization/whatsapp/unanswered-topics/{id}/review";
        yield return "POST api/organization/forms/missing/{id}/review";
        yield return "POST api/organization/forms/{id}/rules/proposals";
        yield return "PUT api/organization/forms/{id}/suggestions";
        foreach (var inbox in new[] { "customers", "internal" })
        {
            var conversation = $"POST api/organization/whatsapp/{inbox}/conversations/{{id}}";
            yield return conversation + "/assistant-mode";
            yield return conversation + "/pin";
            yield return conversation + "/resolve";
            yield return conversation + "/suggestions/{suggestionid}/send";
            yield return conversation + "/suggestions/{suggestionid}/dismiss";
        }
    }

    // Las pendientes se eliminan cuando entra el writer de la acción. Las exclusiones tienen un motivo de canal.
    private static Dictionary<string, string> Exemptions() =>
        File.ReadLines(Path.Combine(SolutionRoot.FullPath, "tests", "ArquitecturaBaseMultitenant.ArchitectureTests", "McpWriteCoverage.tsv"))
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('\t', 2))
            .ToDictionary(parts => parts[0], parts => parts[1], Routes);
}
