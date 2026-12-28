using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>La vista previa usa la credencial elegida y no entrega secretos ni simula actividad.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class IntegrationToolsEndpointTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Path = "/api/organization/integrations/tools";

    [Fact]
    public async Task Preview_matches_the_protocol_and_does_not_use_the_credential()
    {
        using var owner = McpTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, account, "Herramientas de prueba", Ct);
        await McpTestData.EnableAsync(factory, organization);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        var (id, secret) = await McpTestData.IssueWithIdAsync(owner, Permissions.Audit.Read);
        var preview = await owner.GetFromJsonAsync<JsonElement>($"{Path}?credentialId={id}", Ct);
        Assert.EndsWith("/mcp", preview.GetProperty("address").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secret, preview.GetRawText(), StringComparison.Ordinal);
        Assert.True(!preview.TryGetProperty("lastUsedAtUtc", out var last) || last.ValueKind == JsonValueKind.Null);
        var tools = preview.GetProperty("tools").EnumerateArray().ToArray();
        Assert.All(tools, tool =>
        {
            Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("title").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(tool.GetProperty("example").GetString()));
        });
        Assert.Contains(tools, tool => tool.GetProperty("saves").GetBoolean() && !tool.GetProperty("visible").GetBoolean());
        var visible = tools.Where(tool => tool.GetProperty("visible").GetBoolean()).Select(tool => tool.GetProperty("name").GetString());
        using var mcp = McpTestData.Client(factory);
        Assert.Equal(await McpTestData.ToolsAsync(mcp, secret), visible);
        var after = await owner.GetFromJsonAsync<JsonElement>($"{Path}?credentialId={id}", Ct);
        Assert.True(after.GetProperty("lastUsedAtUtc").GetDateTime() > DateTime.MinValue);
        var all = await owner.GetFromJsonAsync<JsonElement>(Path, Ct);
        Assert.Equal(tools.Select(row => row.GetProperty("name").GetString()),
            all.GetProperty("tools").EnumerateArray().Select(row => row.GetProperty("name").GetString()));
        Assert.All(all.GetProperty("tools").EnumerateArray(), tool =>
            Assert.True(!tool.TryGetProperty("visible", out var flag) || flag.ValueKind == JsonValueKind.Null));
        var detail = await owner.GetFromJsonAsync<JsonElement>($"/api/organization/integrations/{id}", Ct);
        using var revoked = await AccountJourney.PostAsync(owner, $"/api/organization/integrations/{id}/revoke",
            new { version = detail.GetProperty("version").GetUInt32() }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        var inactive = await owner.GetFromJsonAsync<JsonElement>($"{Path}?credentialId={id}", Ct);
        Assert.All(inactive.GetProperty("tools").EnumerateArray(), tool => Assert.False(tool.GetProperty("visible").GetBoolean()));
    }

    [Fact]
    public async Task Revocation_during_preview_removes_the_previous_visibility_before_delivery()
    {
        Func<Task>? revoke = null;
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Scoped<IIntegrationToolCatalog>(provider =>
                new RevokingCatalog(provider.GetRequiredService<McpCapabilityCatalog>(), () => revoke!())))));
        using var owner = McpTestData.Client(host);
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, account, "Revocación durante la consulta", Ct);
        await McpTestData.EnableAsync(factory, organization);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        var (id, _) = await McpTestData.IssueWithIdAsync(owner, Permissions.Audit.Read);
        var url = $"/api/organization/integrations/{id}";
        var detail = await owner.GetFromJsonAsync<JsonElement>(url, Ct);
        revoke = async () =>
        {
            var version = detail.GetProperty("version").GetUInt32();
            using var revoked = await AccountJourney.PostAsync(owner, $"{url}/revoke", new { version }, Ct);
            Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        };
        var response = await owner.GetFromJsonAsync<JsonElement>($"{Path}?credentialId={id}", Ct);
        Assert.All(response.GetProperty("tools").EnumerateArray(), tool => Assert.False(tool.GetProperty("visible").GetBoolean()));
    }

    private sealed class RevokingCatalog(McpCapabilityCatalog catalog, Func<Task> revoke) : IIntegrationToolCatalog
    {
        public async Task<IReadOnlyList<IntegrationToolResponse>> DescribeAsync(IntegrationCapabilityCaller.Discovery? discovery,
            bool selected, CancellationToken cancellationToken)
        {
            var tools = await catalog.DescribeAsync(discovery, selected, cancellationToken);
            if (discovery is not null)
            {
                Assert.Contains(tools, row => row.Visible == true);
                await revoke();
            }
            return tools;
        }
    }

    [Fact]
    public async Task Member_without_integration_management_cannot_list_or_preview()
    {
        using var owner = McpTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, account, "Solo administración", Ct);
        await McpTestData.EnableAsync(factory, organization);
        using var member = McpTestData.Client(factory);
        var person = await AccountJourney.RegisterAsync(factory, member, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, organization, person.UserId, Ct);
        await AccountJourney.AuthorizeAsync(member, "business", Ct, organization);
        foreach (var url in new[] { Path, $"{Path}?credentialId={Guid.NewGuid()}" })
        {
            using var response = await member.GetAsync(url, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task Disabled_module_and_foreign_credential_are_not_found()
    {
        using var owner = McpTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var first = await OrganizationJourney.StageAsync(factory, account, "Origen herramientas", Ct);
        await McpTestData.EnableAsync(factory, first);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, first);
        var (id, _) = await McpTestData.IssueWithIdAsync(owner, Permissions.Users.Read);
        using var other = McpTestData.Client(factory);
        var person = await AccountJourney.RegisterAsync(factory, other, Ct);
        var second = await OrganizationJourney.StageAsync(factory, person, "Otro acceso", Ct);
        await AccountJourney.AuthorizeAsync(other, "business", Ct, second);
        using var disabled = await other.GetAsync(Path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, disabled.StatusCode);
        await McpTestData.EnableAsync(factory, second);
        using var own = await other.GetAsync(Path, Ct);
        Assert.Equal(HttpStatusCode.OK, own.StatusCode);
        using var foreign = await other.GetAsync($"{Path}?credentialId={id}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
    }
}
