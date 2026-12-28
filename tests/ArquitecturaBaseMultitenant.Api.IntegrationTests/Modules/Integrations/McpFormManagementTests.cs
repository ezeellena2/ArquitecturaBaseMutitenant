using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>La integración descubre, lee y guarda con los identificadores y versiones que le dio el mismo servidor MCP.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class McpFormManagementTests(ApiFactory factory)
{
    private const string Settings = "org_form_settings_v1";
    private const string Files = "forms_settings_edit_v1";
    private const string Limits = "forms_settings_edit_v2";
    private const string Catalog = "org_form_catalog_v1";
    private const string Options = "catalogoptions_edit_v1";
    private const string Discard = "formcatalogs_discard_v1";
    private const string Topics = "org_form_missing_topics_v1";
    private const string Dismiss = "missingforms_dismiss_v1";
    private const string Documents = "org_form_documents_v1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Both_settings_writers_use_the_current_organization_version_including_the_first_save()
    {
        var (client, organization, _) = await FormsTestData.BusinessAsync(factory, "Límites por MCP");
        using var owner = client;
        await McpTestData.EnableAsync(factory, organization);
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.Manage);
        using var mcp = McpTestData.Client(factory);
        var tools = await McpTestData.ToolsAsync(mcp, token);
        Assert.Contains(Settings, tools);
        Assert.Contains(Files, tools);
        Assert.Contains(Limits, tools);
        Assert.DoesNotContain(Topics, tools);
        Assert.DoesNotContain(Dismiss, tools);
        Assert.True((await McpTestData.CallAsync(mcp, token, Topics, new { page = 1, pageSize = 10 })).TryGetProperty("error", out _));

        var initial = await SettingsAsync();
        Assert.Equal(organization, Id(initial));
        Assert.Equal(0u, Version(initial));
        const int maxFileMiB = FormFileLimits.MinFileMiB;
        var pdfPages = FormDocumentLimits.Minimums.PdfPages;
        var first = new { target = Id(initial), version = Version(initial), maxFileMiB };
        await McpTestData.ReadAsync(mcp, token, Files, first);
        var current = await SettingsAsync();
        Assert.Equal(maxFileMiB, current.GetProperty("maxFileMiB").GetInt32());
        Assert.NotEqual(Version(initial), Version(current));
        await StaleAsync(mcp, token, Files, first);
        await StaleAsync(mcp, token, Limits, new { first.target, first.version, maxFileMiB, pdfPages });

        await McpTestData.ReadAsync(mcp, token, Limits, new { target = Id(current), version = Version(current), maxFileMiB, pdfPages });
        var final = await SettingsAsync();
        Assert.Equal(pdfPages, final.GetProperty("pdfPages").GetInt32());
        Assert.NotEqual(Version(current), Version(final));

        async Task<JsonElement> SettingsAsync() => (await McpTestData.ReadAsync(mcp, token, Settings, new { })).GetProperty("value");
    }

    [Fact]
    public async Task Catalog_details_supply_the_option_key_and_the_version_for_editing_or_discarding()
    {
        var (client, organization, ownerId) = await FormsTestData.BusinessAsync(factory, "Repuestos por MCP");
        using var owner = client;
        await McpTestData.EnableAsync(factory, organization);
        await FormsTestData.CreateManualAsync(factory, organization, "Repuestos", ("RD", "Rueda"));
        await FormCatalogProposalActionScenarios.SeedAsync(factory, organization, ownerId, "Propuesta", proposed: true, Ct);
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.CatalogsManage);
        using var mcp = McpTestData.Client(factory);
        var tools = await McpTestData.ToolsAsync(mcp, token);
        Assert.Contains(Catalog, tools);
        Assert.Contains(Options, tools);
        Assert.Contains(Discard, tools);
        Assert.DoesNotContain(Settings, tools);

        var catalog = await CatalogAsync("Repuestos");
        var key = Option(catalog).GetProperty("code").GetString();
        var edit = new
        {
            target = Id(catalog),
            version = Version(catalog),
            options = new[] { new { op = "change", key, row = new { text = "Rueda grande" } } },
        };
        await McpTestData.ReadAsync(mcp, token, Options, edit);
        await StaleAsync(mcp, token, Options, edit);
        var current = await CatalogAsync("Repuestos");
        Assert.Equal("Rueda grande", Option(current).GetProperty("text").GetString());
        Assert.NotEqual(Version(catalog), Version(current));

        var proposal = await CatalogAsync("Propuesta");
        Assert.True(proposal.GetProperty("isProposal").GetBoolean());
        var removed = await McpTestData.ReadAsync(mcp, token, Discard, new { target = Id(proposal), version = Version(proposal) });
        Assert.True(removed.GetProperty("removed").GetBoolean());
        await McpTestData.RejectedAsync(mcp, token, Catalog, new { catalogId = Id(proposal), page = 1, pageSize = 10 }, FormCatalogErrors.NotFound.Code);

        async Task<JsonElement> CatalogAsync(string search)
        {
            var page = await McpTestData.ReadAsync(mcp, token, "org_form_catalogs_v1", new { page = 1, pageSize = 10, search });
            var catalogId = Id(Assert.Single(page.GetProperty("value").GetProperty("items").EnumerateArray()));
            return (await McpTestData.ReadAsync(mcp, token, Catalog, new { catalogId })).GetProperty("value");
        }

        static JsonElement Option(JsonElement row) => Assert.Single(row.GetProperty("options").GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task A_review_in_the_app_requires_a_fresh_read_before_dismissing_a_missing_topic()
    {
        var scenario = await new ConversationTopicActionScenarios().PrepareAsync(factory, "missingforms.dismiss@1", Ct);
        using var owner = scenario.Client;
        await AssistantTestData.EnableAsync(factory, scenario.TenantId);
        await McpTestData.EnableAsync(factory, scenario.TenantId);
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.Manage);
        using var mcp = McpTestData.Client(factory);
        var tools = (await McpTestData.RpcAsync(mcp, token, "tools/list", new { })).GetProperty("result")
            .GetProperty("tools").EnumerateArray().ToDictionary(tool => tool.GetProperty("name").GetString()!, StringComparer.Ordinal);
        Assert.True(tools[Topics].GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean());
        Assert.True(tools[Dismiss].GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
        var original = await TopicAsync("Pending");
        var target = Id(original);
        using var reviewed = await AccountJourney.PostAsync(owner, $"/api/organization/forms/missing/{target:D}/review",
            new { version = Version(original) }, Ct);
        Assert.True(reviewed.IsSuccessStatusCode, await reviewed.Content.ReadAsStringAsync(Ct));

        await StaleAsync(mcp, token, Dismiss, new { target, version = Version(original) });
        var current = await TopicAsync("Open");
        Assert.NotEqual(Version(original), Version(current));
        await McpTestData.ReadAsync(mcp, token, Dismiss, new { target = Id(current), version = Version(current) });
        Assert.Equal(target, Id(await TopicAsync("Dismissed")));

        async Task<JsonElement> TopicAsync(string status)
        {
            var page = await McpTestData.ReadAsync(mcp, token, Topics, new { page = 1, pageSize = 10, search = scenario.Valid.Target, status });
            return Assert.Single(page.GetProperty("value").GetProperty("items").EnumerateArray());
        }
    }

    [Fact]
    public async Task A_records_reader_can_check_documents_without_other_management_tools()
    {
        var (client, organization, _) = await FormsTestData.BusinessAsync(factory, "Documentos por MCP");
        using var owner = client;
        await McpTestData.EnableAsync(factory, organization);
        var token = await McpTestData.IssueAsync(owner, Permissions.Forms.RecordsRead);
        using var mcp = McpTestData.Client(factory);
        var tools = await McpTestData.ToolsAsync(mcp, token);
        Assert.Contains(Documents, tools);
        Assert.DoesNotContain(Topics, tools);
        Assert.DoesNotContain("formdocuments_discard_v1", tools);
        var page = await McpTestData.ReadAsync(mcp, token, Documents, new { page = 1, pageSize = 10 });
        Assert.Empty(page.GetProperty("value").GetProperty("items").EnumerateArray());
        Assert.True((await McpTestData.CallAsync(mcp, token, Files, new { target = organization, version = 0, maxFileMiB = 1 }))
            .TryGetProperty("error", out _));
    }

    private static Task<JsonElement> StaleAsync(HttpClient mcp, string token, string tool, object arguments) =>
        McpTestData.RejectedAsync(mcp, token, tool, arguments, RequestErrors.ConcurrencyConflict.Code);

    private static Guid Id(JsonElement row) => row.GetProperty("id").GetGuid();

    private static uint Version(JsonElement row) => row.GetProperty("version").GetUInt32();
}
