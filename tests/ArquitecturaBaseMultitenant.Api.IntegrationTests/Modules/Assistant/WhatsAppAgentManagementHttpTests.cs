using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

[Collection(ApiTestGroup.Name)]
public sealed class WhatsAppAgentManagementHttpTests(ApiFactory factory)
{
    private const string Agents = "/api/organization/whatsapp/assistant/agents";
    private const string Teams = "/api/organization/whatsapp/teams";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_new_organization_lists_its_primary_named_after_it_and_the_first_new_assistant_is_a_secondary()
    {
        using var browser = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, browser, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, account, "Delta Principal HTTP", Ct);
        await AccountJourney.AuthorizeAsync(browser, "business", Ct, organization);
        await EnableAsync(organization);

        var listed = (await browser.GetFromJsonAsync<PagedResult<WhatsAppAgentListItemResponse>>(Agents, Ct))!;
        var primary = Assert.Single(listed.Items);
        Assert.True(primary.IsPrimary);
        Assert.True(primary.IsActive);
        Assert.Equal("Delta Principal HTTP", primary.Name);
        using var detail = await browser.GetAsync($"{Agents}/{primary.Id:D}", Ct);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);

        using var created = await CreateAsync(browser, Guid.NewGuid(), "Delta Ventas");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var after = (await browser.GetFromJsonAsync<PagedResult<WhatsAppAgentListItemResponse>>(Agents, Ct))!;
        Assert.Equal(2, after.TotalCount);
        Assert.Equal(primary.Id, Assert.Single(after.Items, item => item.IsPrimary).Id);
    }

    [Fact]
    public async Task Create_replays_by_reference_and_the_directory_and_detail_remain_tenant_scoped()
    {
        using var browser = AssistantTestData.Client(factory);
        await AssertManagementRoutesAsync(browser, HttpStatusCode.Unauthorized);
        var account = await AccountJourney.RegisterAsync(factory, browser, Ct);
        var organization = await OrganizationJourney.StageAsync(factory, account, "Directorio HTTP", Ct);
        var other = await OrganizationJourney.StageAsync(factory, account, "Otro directorio HTTP", Ct);
        await AccountJourney.AuthorizeAsync(browser, "business", Ct, organization);
        await AssertManagementRoutesAsync(browser, HttpStatusCode.NotFound);
        await EnableAsync(organization);
        await EnableAsync(other);
        using var withoutManage = AssistantTestData.Client(factory);
        var member = await AccountJourney.RegisterAsync(factory, withoutManage, Ct);
        await OrganizationJourney.AddActiveMemberAsync(factory, organization, member.UserId, Ct);
        await AccountJourney.AuthorizeAsync(withoutManage, "business", Ct, organization);
        await AssertManagementRoutesAsync(withoutManage, HttpStatusCode.Forbidden);

        var key = Guid.NewGuid();
        using var created = await CreateAsync(browser, key, "Ventas");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var detail = (await created.Content.ReadFromJsonAsync<WhatsAppAgentDetailResponse>(AssistantTestData.HttpJson, Ct))!;
        Assert.NotNull(detail.Maximums);
        Assert.Equal($"{Agents}/{detail.Id:D}", created.Headers.Location?.OriginalString);
        using var replayed = await CreateAsync(browser, key, "Ventas");
        Assert.Equal(HttpStatusCode.Created, replayed.StatusCode);
        Assert.Equal(detail.Id, (await replayed.Content.ReadFromJsonAsync<WhatsAppAgentDetailResponse>(AssistantTestData.HttpJson, Ct))!.Id);
        Assert.Equal("true", Assert.Single(replayed.Headers.GetValues("Idempotent-Replayed")));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            using var tenant = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(organization, TenantKind.Business);
            var source = scope.ServiceProvider.GetRequiredService<IConversationAgentSettings>();
            for (var i = 0; i < 10; i++)
                Assert.True((await source.CreateAsync($"Soporte {i:D2}", Ct)).IsSuccess);
        }
        var first = (await browser.GetFromJsonAsync<PagedResult<WhatsAppAgentListItemResponse>>(Agents + "?page=1&pageSize=10", Ct))!;
        var second = (await browser.GetFromJsonAsync<PagedResult<WhatsAppAgentListItemResponse>>(Agents + "?page=2&pageSize=10", Ct))!;
        Assert.True(first.Items[0].IsPrimary);
        Assert.Equal(12, first.TotalCount);
        Assert.Equal(2, second.Items.Count);
        Assert.Empty(first.Items.Select(item => item.Id).Intersect(second.Items.Select(item => item.Id)));
        var counts = (await browser.GetFromJsonAsync<WhatsAppAgentFilterCountsResponse>(Agents + "/filter-counts", Ct))!;
        Assert.Equal(new WhatsAppAgentFilterCountsResponse(12, 12, 0), counts);

        foreach (var change in new[] { "deactivation", "reactivation" })
        {
            // Sin versión es un pedido inválido, no un choque con otra edición.
            using var withoutVersion = await browser.PostAsJsonAsync($"{Agents}/{detail.Id:D}/{change}", new { }, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, withoutVersion.StatusCode);
            using var problem = JsonDocument.Parse(await withoutVersion.Content.ReadAsStringAsync(Ct));
            Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("version", out _));
        }
        using var removed = await browser.PostAsJsonAsync($"{Agents}/{detail.Id:D}/deactivation", new { detail.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        var deactivated = await removed.Content.ReadFromJsonAsync<VersionResponse>(Ct);
        using var stale = await browser.PostAsJsonAsync($"{Agents}/{detail.Id:D}/reactivation", new { detail.Version }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var restored = await browser.PostAsJsonAsync($"{Agents}/{detail.Id:D}/reactivation", new { deactivated!.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        await AccountJourney.AuthorizeAsync(browser, "business", Ct, other);
        using var missing = await browser.GetAsync($"{Agents}/{detail.Id:D}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private static async Task AssertManagementRoutesAsync(HttpClient browser, HttpStatusCode expected)
    {
        var agent = Guid.NewGuid();
        var team = Guid.NewGuid();
        (HttpMethod Method, string Url, object? Body)[] routes =
        [
            (HttpMethod.Get, Agents, null),
            (HttpMethod.Get, Agents + "/filter-counts", null),
            (HttpMethod.Post, Agents, new { name = "Soporte" }),
            (HttpMethod.Get, $"{Agents}/{agent:D}", null),
            (HttpMethod.Put, $"{Agents}/{agent:D}", new { version = 1 }),
            (HttpMethod.Post, $"{Agents}/{agent:D}/deactivation", new { version = 1 }),
            (HttpMethod.Post, $"{Agents}/{agent:D}/reactivation", new { version = 1 }),
            (HttpMethod.Post, $"{Agents}/{agent:D}/test", new { inbox = "Customers", messages = new[] { "Hola" } }),
            (HttpMethod.Put, $"{Teams}/{team:D}/assistant", new { version = 1 }),
        ];
        foreach (var (method, url, body) in routes)
        {
            using var request = new HttpRequestMessage(method, url) { Content = body is null ? null : JsonContent.Create(body) };
            if (method == HttpMethod.Post && url == Agents)
                request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("D"));
            using var response = await browser.SendAsync(request, Ct);
            Assert.True(response.StatusCode == expected, $"{method} {url}: {response.StatusCode}");
        }
    }

    private async Task EnableAsync(Guid organization)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            var flags = services.GetRequiredService<ITenantFeatureRepository>();
            foreach (var key in new[] { WhatsAppFeature.Key, "assistant" })
                flags.Add(TenantFeature.Create(organization, key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System, Guid.Empty,
                organization, "Habilitar directorio para la prueba", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private static async Task<HttpResponseMessage> CreateAsync(HttpClient browser, Guid key, string name)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Agents) { Content = JsonContent.Create(new { name }) };
        request.Headers.Add("Idempotency-Key", key.ToString("D"));
        return await browser.SendAsync(request, Ct);
    }
}
