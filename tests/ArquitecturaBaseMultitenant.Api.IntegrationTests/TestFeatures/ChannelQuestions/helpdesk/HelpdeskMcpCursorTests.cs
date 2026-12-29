using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations.McpTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.ChannelQuestions.Helpdesk;

/// <summary>SP-13. Tanto el formulario HTTP como la herramienta MCP indican el argumento que corresponde corregir.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskMcpCursorTests(ApiFactory factory)
{
    [Fact]
    public async Task Truncated_cursor_reports_after_over_http_and_cursor_in_the_mcp_tool_error()
    {
        var ct = TestContext.Current.CancellationToken;
        using var host = HelpdeskTestHost.Installed(factory);
        using var owner = Client(host);
        var account = await AccountJourney.RegisterAsync(host, owner, ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, account, "Cursores por canal");
        await EnableAsync(factory, tenant);
        var token = await IssueAsync(owner, Permissions.Helpdesk.ReadAll);

        using var response = await owner.GetAsync("/api/organization/helpdesk/requests?after=AA", ct);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        Assert.Equal(ValidationError.ErrorCode, problem.GetProperty("code").GetString());
        var reason = Assert.Single(problem.GetProperty("errors").GetProperty("after").EnumerateArray()).GetString();
        Assert.False(string.IsNullOrWhiteSpace(reason));

        using var client = Client(host);
        var rejected = await RejectedAsync(client, token, "org_helpdesk_requests_v1", new { cursor = "AA" }, ValidationError.ErrorCode);
        Assert.Equal(reason, Assert.Single(rejected.GetProperty("errors").GetProperty("cursor").EnumerateArray()).GetString());
        Assert.False(string.IsNullOrWhiteSpace(rejected.GetProperty("traceId").GetString()));
    }
}
