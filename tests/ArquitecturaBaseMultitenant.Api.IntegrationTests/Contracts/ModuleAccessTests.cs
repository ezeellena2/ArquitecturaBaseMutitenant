using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>VP-06. La clave desconocida no se revela y la lectura de Plataforma no permite decidir ni ofrecer.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ModuleAccessTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private HttpClient Client() => factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    [Fact]
    public async Task Owner_cannot_infer_hidden_modules_or_cancel_an_unknown_request()
    {
        using var client = Client();
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, account, "Organización de módulos", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        const string path = "/api/organization/modules";
        using var list = await client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        using var detail = await client.GetAsync(path + "?key=unknown", Ct);
        using var request = await AccountJourney.PostAsync(client, path + "/unknown/requests", new { }, Ct);
        using var cancel = await client.DeleteAsync($"{path}/requests/{Guid.NewGuid():D}?version=1", Ct);
        await MissingAsync(detail, TenantFeatureErrors.NotFoundCode);
        await MissingAsync(request, TenantFeatureErrors.NotFoundCode);
        await MissingAsync(cancel, ModuleRequestErrors.NotFoundCode);
    }

    [Fact]
    public async Task Platform_reader_can_list_and_count_but_cannot_offer_or_decide()
    {
        using var client = Client();
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, [PlatformPermissions.Modules.Read], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        const string path = "/api/platform/modules";
        using var catalog = await client.GetAsync(path, Ct);
        using var counts = await client.GetAsync(path + "/requests/filter-counts", Ct);
        using var invalid = await client.GetAsync(path + "/requests/paged?pageSize=3", Ct);
        Assert.Equal(HttpStatusCode.OK, catalog.StatusCode);
        Assert.Equal(HttpStatusCode.OK, counts.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var change = await client.PutAsJsonAsync(path + "/unknown", new { offered = true, version = 0, reason = "Oferta" }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, change.StatusCode);
        foreach (var action in new[] { "approve", "reject" })
        {
            using var result = await PlatformJourney.PostAsync(client, $"{path}/requests/{Guid.NewGuid():D}/{action}", new { version = 1 }, Ct);
            Assert.Equal(HttpStatusCode.Forbidden, result.StatusCode);
        }
    }

    private static async Task MissingAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(code, problem!.RootElement.GetProperty("code").GetString());
    }
}
