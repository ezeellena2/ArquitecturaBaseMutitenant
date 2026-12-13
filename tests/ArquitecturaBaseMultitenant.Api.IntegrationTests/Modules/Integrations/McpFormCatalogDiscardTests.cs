using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

[Collection(ApiTestGroup.Name)]
public sealed class McpFormCatalogDiscardTests(ApiFactory factory)
{
    private const string Tool = "formcatalogs_discard_v1";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_writer_requires_the_route_permission_an_exact_pending_id_and_its_current_version()
    {
        using var owner = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var person = await AccountJourney.RegisterAsync(factory, owner, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, person, "Descarte por integración", Ct);
        var other = await OrganizationJourney.StageAsync(factory, person, "Catálogo de otra organización", Ct);
        await FormsTestData.EnableAsync(factory, organization);
        await FormsTestData.EnableAsync(factory, other);
        await EnableIntegrationsAsync(organization);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, organization);
        var pending = await FormCatalogProposalActionScenarios.SeedAsync(factory, organization, person.UserId,
            "Propuesta local", proposed: true, Ct);
        var ordinary = await FormCatalogProposalActionScenarios.SeedAsync(factory, organization, person.UserId,
            "Catálogo activo", proposed: false, Ct);
        var foreign = await FormCatalogProposalActionScenarios.SeedAsync(factory, other, person.UserId,
            "Propuesta ajena", proposed: true, Ct);

        var managerRole = await OrganizationUserActionScenarios.CreateRoleAsync(owner, "Descarte por MCP",
            Permissions.Forms.CatalogsManage, null, Ct);
        var readerRole = await OrganizationUserActionScenarios.CreateRoleAsync(owner, "Lectura por MCP",
            Permissions.Forms.CatalogsRead, null, Ct);
        var writer = await IssueAsync(owner, "Descarte por credencial", managerRole);
        var reader = await IssueAsync(owner, "Lectura por credencial", readerRole);
        using var mcp = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

        var denied = await CallAsync(mcp, reader, new { target = pending.Id, version = pending.Version });
        Assert.True(denied.TryGetProperty("error", out _));
        await AssertCodeAsync(mcp, writer, new { target = pending.Name, version = pending.Version }, ValidationError.ErrorCode);
        await AssertCodeAsync(mcp, writer, new { target = pending.Id }, ValidationError.ErrorCode);
        await AssertCodeAsync(mcp, writer, new { target = foreign.Id, version = foreign.Version }, FormCatalogErrors.NotFound.Code);
        await AssertCodeAsync(mcp, writer, new { target = ordinary.Id, version = ordinary.Version }, FormCatalogErrors.NotFound.Code);
        await AssertCodeAsync(mcp, writer, new { target = pending.Id, version = pending.Version + 1 }, RequestErrors.ConcurrencyConflict.Code);

        using var unchanged = await owner.GetAsync($"{FormsTestData.Catalogs}/{pending.Id:D}", Ct);
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
        var saved = await CallAsync(mcp, writer, new { target = pending.Id, version = pending.Version });
        Assert.True(saved.GetProperty("result").GetProperty("structuredContent").GetProperty("removed").GetBoolean());
        using var removed = await owner.GetAsync($"{FormsTestData.Catalogs}/{pending.Id:D}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, removed.StatusCode);
    }

    private async Task EnableIntegrationsAsync(Guid organization)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(organization, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, organization, "Habilitación en la prueba",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private static async Task<string> IssueAsync(HttpClient owner, string name, Guid roleId)
    {
        using var created = await AccountJourney.PostAsync(owner, "/api/organization/integrations",
            new { name, roles = new[] { new { roleId } }, expiresInDays = 90 }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("secret").GetString()!;
    }

    private static async Task AssertCodeAsync(HttpClient client, string token, object args, string code)
    {
        var response = await CallAsync(client, token, args);
        var result = response.GetProperty("result");
        Assert.True(result.GetProperty("isError").GetBoolean());
        Assert.Equal(code, result.GetProperty("structuredContent").GetProperty("code").GetString());
    }

    private static async Task<JsonElement> CallAsync(HttpClient client, string token, object args)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/call", @params = new { name = Tool, arguments = args } }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        using var response = await client.SendAsync(request, Ct);
        var payload = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, payload);
        if (response.Content.Headers.ContentType?.MediaType == "text/event-stream")
            payload = payload.Split('\n').First(line => line.StartsWith("data:", StringComparison.Ordinal))[5..];
        using var json = JsonDocument.Parse(payload);
        return json.RootElement.Clone();
    }
}
