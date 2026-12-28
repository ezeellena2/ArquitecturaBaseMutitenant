using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>El catálogo de la organización sale por MCP. Una credencial con administración sigue sin poder pedir ni cancelar.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class McpModuleTests(ApiFactory factory)
{
    [Fact]
    public async Task Only_the_current_organization_can_be_read_and_management_never_grants_module_writes()
    {
        var ct = TestContext.Current.CancellationToken;
        using var owner = McpTestData.Client(factory);
        var person = await AccountJourney.RegisterAsync(factory, owner, ct);
        var org = await OrganizationJourney.StageAsync(factory, person, "Consulta de módulos", ct);
        await McpTestData.EnableAsync(factory, org);
        await AccountJourney.AuthorizeAsync(owner, "business", ct, org);
        var token = await McpTestData.IssueAsync(owner, Permissions.Modules.Manage);
        var restricted = await McpTestData.IssueAsync(owner, Permissions.Roles.Read);
        using var client = McpTestData.Client(factory);
        const string read = "org_modules_v1";
        var tools = await McpTestData.ToolsAsync(client, token);
        Assert.Contains(read, tools);
        Assert.Contains("help://modules.organization", await McpTestData.ResourcesAsync(client, token));
        Assert.DoesNotContain("help://modules.organization", await McpTestData.ResourcesAsync(client, restricted));
        var catalog = (await McpTestData.ReadAsync(client, token, read, new { })).GetProperty("value");
        Assert.Contains(catalog.GetProperty("items").EnumerateArray(), row => row.GetProperty("state").GetString() == "On");
        Assert.All(catalog.GetProperty("items").EnumerateArray(), item => Assert.False(item.GetProperty("canRequest").GetBoolean()));
        foreach (var write in new[] { "modules_request_v1", "modules_withdraw_v1", "moduleoffers_edit_v1",
            "modulerequests_approve_v1", "modulerequests_reject_v1", "platform_module_requests_v1", "platform_modules_v1",
            "platform_organization_modules_v1" })
        {
            Assert.DoesNotContain(write, tools);
            Assert.True((await McpTestData.CallAsync(client, token, write, new { })).TryGetProperty("error", out _));
        }
        Assert.DoesNotContain(read, await McpTestData.ToolsAsync(client, restricted));
        Assert.True((await McpTestData.CallAsync(client, restricted, read, new { })).TryGetProperty("error", out _));
    }
}
