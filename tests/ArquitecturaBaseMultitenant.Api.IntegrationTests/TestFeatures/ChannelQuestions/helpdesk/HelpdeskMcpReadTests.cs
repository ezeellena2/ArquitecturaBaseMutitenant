using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations.McpTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.ChannelQuestions.Helpdesk;

/// <summary>SP-13. Una credencial de organización nunca representa al autor ni a un operador.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskMcpReadTests(ApiFactory factory)
{
    private const string List = "org_helpdesk_requests_v1";
    private const string Limits = "org_helpdesk_limits_v1";
    private const string Report = "helpdesk_requests_v1";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Organization_credentials_only_read_visible_fields_and_never_inherit_personal_or_platform_access()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var owner = Client(host);
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, account, "Soporte canales");
        await EnableAsync(factory, tenant);
        using var client = Client(host);
        var request = Permissions.Helpdesk.Request;
        var read = Permissions.Helpdesk.ReadAll;
        var both = await IssueAsync(owner, request, read);
        var tools = await ToolsAsync(client, both);
        Assert.Contains(Limits, tools);
        Assert.Contains(List, tools);
        Assert.Contains(Report, tools);
        foreach (var key in new[] { "my_helpdesk_requests_v1", "my_helpdesk_request_v1",
            "platform_helpdesk_requests_v1", "platform_helpdesk_summary_v1", "platform_helpdesk_settings_v1" })
            await DeniedAsync(client, both, tools, key);

        var none = await IssueAsync(owner, Permissions.Audit.Read);
        var unavailable = await ToolsAsync(client, none);
        foreach (var key in new[] { Limits, List, Report })
            await DeniedAsync(client, none, unavailable, key);
        var own = await IssueAsync(owner, request);
        var personal = await ToolsAsync(client, own);
        await DeniedAsync(client, own, personal, List);
        await DeniedAsync(client, own, personal, Report);
        var limits = (await ReadAsync(client, own, Limits, new { })).GetProperty("value");
        var web = await owner.GetFromJsonAsync<JsonElement>("/api/organization/helpdesk/limits", Ct);
        Assert.Equal(web.GetProperty("requestsPerHour").GetInt32(), limits.GetProperty("requestsPerHour").GetInt32());

        var all = await IssueAsync(owner, read);
        await DeniedAsync(client, all, await ToolsAsync(client, all), Limits);
        const string title = "Anexo reservado";
        using var submitted = await HelpdeskRequestPersistenceTests.SubmitAsync(owner, Guid.NewGuid().ToString("N"), title);
        submitted.EnsureSuccessStatusCode();
        var list = (await ReadAsync(client, all, List, new { })).GetProperty("value");
        var row = Assert.Single(list.GetProperty("items").EnumerateArray());
        Assert.DoesNotContain(title, list.ToString());
        Assert.DoesNotContain("Falla de prueba", list.ToString());
        Assert.False(row.TryGetProperty("description", out _));
        var hidden = (await ReadAsync(client, both, List, new { search = title })).GetProperty("value");
        Assert.Empty(hidden.GetProperty("items").EnumerateArray());
        var report = await ReadAsync(client, all, Report, new { metrics = new[] { new { key = "count" } } });
        Assert.DoesNotContain(title, report.ToString());
        Assert.Equal("1", report.GetProperty("rows")[0][0].ToString());
        var visible = await owner.GetFromJsonAsync<JsonElement>("/api/organization/helpdesk/requests", Ct);
        Assert.Equal(visible.GetProperty("totalCount").GetInt32(), list.GetProperty("totalCount").GetInt32());
        Assert.Equal(visible.GetProperty("items")[0].GetProperty("id").GetGuid(), row.GetProperty("id").GetGuid());
        using var absent = Client(factory);
        var withoutModule = await ToolsAsync(absent, both);
        foreach (var key in new[] { Limits, List, Report })
            await DeniedAsync(absent, both, withoutModule, key);
    }

    [Fact]
    public async Task Technical_detail_reads_only_the_shared_support_replies_in_its_organization()
    {
        const string detail = "org_helpdesk_request_v1";
        using var host = HelpdeskTestHost.Installed(factory);
        using var owner = Client(host);
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, owner, account, "Lectura de respuestas");
        await EnableAsync(factory, tenant);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var shared = await HelpdeskReplyReaderTests.SeedAsync(services, account.UserId, HelpdeskVisibility.Shared);
        var personal = await HelpdeskReplyReaderTests.SeedAsync(services, account.UserId, HelpdeskVisibility.Private);
        using var client = Client(host);
        var token = await IssueAsync(owner, Permissions.Helpdesk.ReadAll);
        var tools = await ToolsAsync(client, token);
        Assert.Contains(detail, tools);
        await DeniedAsync(client, token, tools, "my_helpdesk_messages_v1");
        var value = (await ReadAsync(client, token, detail, new { id = shared.Id })).GetProperty("value");
        Assert.Equal(["items", "url"], value.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(5, value.GetProperty("items").GetArrayLength());
        Assert.Equal("Editada", value.GetProperty("items")[0].GetProperty("text").GetString());
        Assert.DoesNotContain(account.UserId.ToString(), value.GetRawText());
        foreach (var id in new[] { personal.Id, Guid.CreateVersion7() })
        {
            var denied = await CallAsync(client, token, detail, new { id });
            Assert.True(denied.GetProperty("result").GetProperty("isError").GetBoolean());
            Assert.DoesNotContain("Editada", denied.GetRawText());
        }
        var limited = await IssueAsync(owner, Permissions.Helpdesk.Request);
        await DeniedAsync(client, limited, await ToolsAsync(client, limited), detail);
        using var absent = Client(factory);
        await DeniedAsync(absent, token, await ToolsAsync(absent, token), detail);
    }

    private static async Task DeniedAsync(HttpClient client, string token, string[] tools, string key)
    {
        Assert.DoesNotContain(key, tools);
        Assert.True((await CallAsync(client, token, key, new { })).TryGetProperty("error", out _), key);
    }
}
