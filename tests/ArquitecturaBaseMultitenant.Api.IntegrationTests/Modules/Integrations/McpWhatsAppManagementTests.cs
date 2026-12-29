using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>Un cliente MCP usa los identificadores y las versiones que acaba de leer. Las versiones anteriores no permiten guardar.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class McpWhatsAppManagementTests(ApiFactory factory)
{
    private const string Agents = "org_whatsapp_assistants_v1";
    private const string Teams = "org_whatsapp_teams_v1";
    private const string Attention = "org_whatsapp_attention_v1";
    private const string Topics = "org_whatsapp_unanswered_topics_v1";
    private const string Settings = "org_whatsapp_settings_v1";
    private const string TeamRoute = "/api/organization/whatsapp/teams";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Deactivation_and_dismissal_warn_the_client_even_when_the_http_verb_is_post()
    {
        using var owner = McpTestData.Client(factory);
        await EnableAsync(owner);
        using var mcp = McpTestData.Client(factory);
        var token = await McpTestData.IssueAsync(owner, Permissions.WhatsApp.Manage);
        var tools = (await McpTestData.RpcAsync(mcp, token, "tools/list", new { })).GetProperty("result")
            .GetProperty("tools").EnumerateArray().ToDictionary(tool => tool.GetProperty("name").GetString()!, StringComparer.Ordinal);
        foreach (var name in new[] { "assistants_remove_v1", "unansweredtopics_dismiss_v1" })
            Assert.True(tools[name].GetProperty("annotations").GetProperty("destructiveHint").GetBoolean(), name);
        Assert.False(tools["assistants_create_v1"].GetProperty("annotations").GetProperty("destructiveHint").GetBoolean());
    }

    [Fact]
    public async Task Editing_assigning_and_deactivating_an_assistant_use_the_versions_from_the_directory_and_team()
    {
        using var owner = McpTestData.Client(factory);
        await EnableAsync(owner);
        using var mcp = McpTestData.Client(factory);
        var token = await McpTestData.IssueAsync(owner, Permissions.WhatsApp.Manage);
        using var created = await WhatsAppAttentionJourney.PostAsync(owner, TeamRoute,
            new { name = "Mesa", inbox = "Customers", memberIds = Array.Empty<Guid>() }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var empty = await ValueAsync(mcp, token, Agents, new { });
        Assert.Empty(empty.GetProperty("items").EnumerateArray());
        await McpTestData.ReadAsync(mcp, token, "assistants_create_v1", new { name = "Ventas", idempotencyKey = Guid.NewGuid() });
        var results = await ValueAsync(mcp, token, Agents, new { search = "Ventas", status = "Active" });
        var assistantId = Id(Assert.Single(results.GetProperty("items").EnumerateArray()));
        var assistant = await ValueAsync(mcp, token, Agents, new { assistantId });
        Assert.False(assistant.TryGetProperty("knowledge", out _));

        const string edit = "assistant_agent_edit_v2";
        await McpTestData.ReadAsync(mcp, token, edit, new { target = Id(assistant), version = Version(assistant), name = "Comercial" });
        await McpTestData.RejectedAsync(mcp, token, edit,
            new { target = assistantId, version = Version(assistant), name = "Otro" }, RequestErrors.ConcurrencyConflict.Code);
        var edited = await ValueAsync(mcp, token, Agents, new { assistantId });
        Assert.Equal("Comercial", edited.GetProperty("name").GetString());

        var team = Assert.Single((await ValueAsync(mcp, token, Teams, new { search = "Mesa" })).GetProperty("items").EnumerateArray());
        var teamId = Id(team);
        Assert.False(team.TryGetProperty("memberPreview", out _));
        const string assign = "whatsappteams_assistant_edit_v1";
        await McpTestData.ReadAsync(mcp, token, assign, new { target = teamId, version = Version(team), assistantId });
        await McpTestData.RejectedAsync(mcp, token, assign,
            new { target = teamId, version = Version(team), assistantId = "primary" }, RequestErrors.ConcurrencyConflict.Code);
        var assigned = await owner.GetFromJsonAsync<JsonElement>($"{TeamRoute}/{teamId:D}", Ct);
        Assert.Equal(assistantId, assigned.GetProperty("assistantId").GetGuid());
        Assert.Equal(Version(assigned), Version(await ValueAsync(mcp, token, Teams, new { teamId })));

        const string remove = "assistants_remove_v1";
        await McpTestData.RejectedAsync(mcp, token, remove, new
        {
            target = assistantId,
            version = assistant.GetProperty("removalVersion").GetUInt32(),
        }, RequestErrors.ConcurrencyConflict.Code);
        var current = await ValueAsync(mcp, token, Agents, new { assistantId });
        Assert.True(current.GetProperty("isActive").GetBoolean());
        await McpTestData.ReadAsync(mcp, token, remove, new
        {
            target = assistantId,
            version = current.GetProperty("removalVersion").GetUInt32(),
        });
        Assert.False((await ValueAsync(mcp, token, Agents, new { assistantId })).GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task Attention_uses_its_own_organization_and_one_version_for_both_inboxes()
    {
        using var owner = McpTestData.Client(factory);
        var organization = await EnableAsync(owner);
        using var mcp = McpTestData.Client(factory);
        var token = await McpTestData.IssueAsync(owner, Permissions.WhatsApp.Manage);
        var attention = await ValueAsync(mcp, token, Attention, new { });
        var target = Id(attention);
        var version = Version(attention);
        Assert.Equal(organization, target);

        const string edit = "whatsappattention_edit_v1";
        await McpTestData.RejectedAsync(mcp, token, edit,
            new { target = Guid.NewGuid(), version, customersMode = "Assistant" }, TenantErrors.NotFoundCode);
        await McpTestData.ReadAsync(mcp, token, edit, new { target, version, customersMode = "Assistant" });
        await McpTestData.RejectedAsync(mcp, token, edit,
            new { target, version, internalMode = "Assistant" }, RequestErrors.ConcurrencyConflict.Code);
        var updated = await ValueAsync(mcp, token, Attention, new { });
        Assert.NotEqual(version, Version(updated));
        Assert.Equal("Assistant", updated.GetProperty("customers").GetProperty("mode").GetString());
        Assert.Equal("Person", updated.GetProperty("internal").GetProperty("mode").GetString());
    }

    [Fact]
    public async Task A_topic_review_invalidates_the_version_read_before_dismissal_and_hides_the_reviewer()
    {
        var scenario = await new ConversationTopicActionScenarios().PrepareAsync(factory, "unansweredtopics.dismiss@1", Ct);
        using var owner = scenario.Client;
        await AssistantTestData.EnableAsync(factory, scenario.TenantId);
        await McpTestData.EnableAsync(factory, scenario.TenantId);
        var token = await McpTestData.IssueAsync(owner, Permissions.WhatsApp.Manage);
        using var mcp = McpTestData.Client(factory);
        var topic = await TopicAsync("Unreviewed");
        var target = Id(topic);
        var version = Version(topic);
        using var reviewed = await owner.PostAsJsonAsync($"/api/organization/whatsapp/unanswered-topics/{target:D}/review", new { version }, Ct);
        Assert.Equal(HttpStatusCode.OK, reviewed.StatusCode);

        const string dismiss = "unansweredtopics_dismiss_v1";
        await McpTestData.RejectedAsync(mcp, token, dismiss, new { target, version }, RequestErrors.ConcurrencyConflict.Code);
        var open = await TopicAsync("Open");
        Assert.Equal(target, Id(open));
        Assert.False(open.TryGetProperty("reviewedBy", out _));
        Assert.False(open.TryGetProperty("description", out _));
        await McpTestData.ReadAsync(mcp, token, dismiss, new { target, version = Version(open) });
        Assert.Equal(target, Id(await TopicAsync("Dismissed")));

        async Task<JsonElement> TopicAsync(string status)
        {
            var page = await ValueAsync(mcp, token, Topics, new { page = 1, pageSize = 10, search = "depósito", status });
            return Assert.Single(page.GetProperty("items").EnumerateArray());
        }
    }

    [Fact]
    public async Task The_permission_and_module_gates_apply_to_discovery_and_direct_calls()
    {
        using var owner = McpTestData.Client(factory);
        var organization = await EnableAsync(owner);
        using var mcp = McpTestData.Client(factory);
        var manager = await McpTestData.IssueAsync(owner, Permissions.WhatsApp.Manage);
        var reader = await McpTestData.IssueAsync(owner, Permissions.Settings.Read);
        var listed = await McpTestData.ToolsAsync(mcp, reader);
        Assert.Contains(Settings, listed);
        Assert.DoesNotContain(Teams, listed);
        await ValueAsync(mcp, reader, Settings, new { });
        Assert.True((await McpTestData.CallAsync(mcp, reader, Teams, new { })).TryGetProperty("error", out _));
        var tools = await McpTestData.ToolsAsync(mcp, manager);
        Assert.DoesNotContain(Settings, tools);
        Assert.True((await McpTestData.CallAsync(mcp, manager, Settings, new { })).TryGetProperty("error", out _));

        await WhatsAppAttentionJourney.DisableAsync(factory, organization, "assistant", Ct);
        var remaining = await McpTestData.ToolsAsync(mcp, manager);
        foreach (var key in new[] { Agents, Attention, Topics })
        {
            Assert.Contains(key, tools);
            Assert.DoesNotContain(key, remaining);
            Assert.True((await McpTestData.CallAsync(mcp, manager, key, new { page = 1, pageSize = 10 })).TryGetProperty("error", out _));
        }
        Assert.Contains(Teams, remaining);
        await ValueAsync(mcp, manager, Teams, new { });
    }

    private async Task<Guid> EnableAsync(HttpClient owner)
    {
        var (_, organization) = await WhatsAppAttentionJourney.OrganizationAsync(factory, factory, owner, Ct);
        await AssistantTestData.EnableAsync(factory, organization);
        await McpTestData.EnableAsync(factory, organization);
        return organization;
    }

    private static async Task<JsonElement> ValueAsync(HttpClient client, string token, string tool, object arguments) =>
        (await McpTestData.ReadAsync(client, token, tool, arguments)).GetProperty("value");

    private static Guid Id(JsonElement item) => item.GetProperty("id").GetGuid();
    private static uint Version(JsonElement item) => item.GetProperty("version").GetUInt32();
}
