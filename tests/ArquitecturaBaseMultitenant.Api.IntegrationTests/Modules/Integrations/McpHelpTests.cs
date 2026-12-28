using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Help;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>
/// El servidor MCP en una instalación sin el módulo que trae los artículos de ayuda: arranca, contesta y no ofrece lo que no tiene.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class McpHelpTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_business_credential_cannot_distinguish_job_queries_or_help_from_invented_names()
    {
        using var owner = McpTestData.Client(factory);
        var person = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, person, "MCP y trabajos", Ct);
        await McpTestData.EnableAsync(factory, organization);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        var token = await McpTestData.IssueAsync(owner, Permissions.Users.Read);
        using var client = McpTestData.Client(factory);
        var tools = await McpTestData.ToolsAsync(client, token);
        var unknown = (await McpTestData.CallAsync(client, token, "no_such_query_v1", new { })).GetProperty("error");
        foreach (var key in new[] { "platform_jobs", "platform_job", "platform_stuck_work", "platform_queues" })
        {
            Assert.DoesNotContain(key + "_v1", tools);
            var denied = (await McpTestData.CallAsync(client, token, key + "_v1", new { })).GetProperty("error");
            Assert.Equal(unknown.GetProperty("code").GetInt32(), denied.GetProperty("code").GetInt32());
            Assert.Equal(unknown.GetProperty("message").GetString(), denied.GetProperty("message").GetString());
        }
        Assert.DoesNotContain("help://platform.jobs", await McpTestData.ResourcesAsync(client, token));
        var help = await McpTestData.RpcAsync(client, token, "resources/read", new { uri = "help://platform.jobs" });
        Assert.Equal("Integrations.Resource.NotFound", help.GetProperty("error").GetProperty("data").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Without_the_module_that_brings_the_articles_the_server_keeps_working_and_offers_no_help()
    {
        using var owner = McpTestData.Client(factory);
        var person = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, person, "MCP sin ayuda", Ct);
        await McpTestData.EnableAsync(factory, organization);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        var token = await McpTestData.IssueAsync(owner, Permissions.Users.Read);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHelpArticleReader>();
            services.AddConversationPorts();
        }));
        using var mcp = McpTestData.Client(host);

        var tools = await McpTestData.ToolsAsync(mcp, token);

        Assert.Contains("org_users_v1", tools);
        Assert.Contains("submit_feedback_v1", tools);
        Assert.DoesNotContain("org_help_v1", tools);
        Assert.True((await McpTestData.CallAsync(mcp, token, "org_help_v1", new { })).TryGetProperty("error", out _));
        Assert.Empty(await McpTestData.ResourcesAsync(mcp, token));
        Assert.True((await McpTestData.RpcAsync(mcp, token, "resources/read", new { uri = "help://business.home" })).TryGetProperty("error", out _));
        var users = await McpTestData.ReadAsync(mcp, token, "org_users_v1", new { page = 1, pageSize = 10 });
        Assert.Equal(1, users.GetProperty("value").GetProperty("totalCount").GetInt32());
    }
}
