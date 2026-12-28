using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>El front valida las respuestas de la API. Un catálogo de prueba mantiene estables los ejemplos al quitar módulos.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ModuleContractExamplesTests(ApiFactory factory)
{
    private const string Organization = "/api/organization/modules";
    private const string Platform = "/api/platform/modules";
    private const string Requests = Platform + "/requests";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly ContractExampleRecorder examples = new("modules.json");

    [Fact]
    public async Task Record_the_organization_and_platform_contracts()
    {
        var module = new TestAreaCapabilitySource();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IFeatureDefinitionContributor>(module);
            services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new ExampleCatalog(module.Definitions)));
        }));
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenant = await OrganizationJourney.StageAsync(host, account, "Ejemplo de módulos", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenant);
        await RecordAsync("O01", Organization, owner.GetAsync(Organization, Ct));
        await RecordAsync("O01-missing", Organization, owner.GetAsync(Organization + "?key=unknown", Ct), HttpStatusCode.NotFound);
        await RecordAsync("O03-missing", Organization + "/{key}/requests",
            AccountJourney.PostAsync(owner, Organization + "/unknown/requests", new { }, Ct), HttpStatusCode.NotFound);
        await RecordAsync("O04-missing", Organization + "/requests/{id}",
            owner.DeleteAsync($"{Organization}/requests/{Guid.NewGuid():D}?version=1", Ct), HttpStatusCode.NotFound);
        await RecordAsync("P01-denied", Platform, owner.GetAsync(Platform, Ct), HttpStatusCode.Forbidden);

        using var manager = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId,
            [PlatformPermissions.Modules.Manage, PlatformPermissions.Tenants.Manage], Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);
        var catalog = await RecordAsync("P01", Platform, manager.GetAsync(Platform, Ct));
        var offer = Assert.Single(catalog.EnumerateArray());
        Assert.False(offer.GetProperty("offered").GetBoolean());
        Assert.Equal(0u, offer.GetProperty("version").GetUInt32());
        Assert.Equal(0, offer.GetProperty("organizationsOn").GetInt32());
        await RecordAsync("P03-missing", Platform + "/{key}", manager.PutAsJsonAsync(Platform + "/unknown",
            new { offered = true, version = 0, reason = "Oferta de ejemplo" }, Ct), HttpStatusCode.NotFound);
        await RecordAsync("P05", Requests + "/paged", manager.GetAsync(Requests + "/paged", Ct));
        await RecordAsync("P05-invalid", Requests + "/paged", manager.GetAsync(Requests + "/paged?pageSize=3", Ct),
            HttpStatusCode.BadRequest);
        await RecordAsync("P06", Requests + "/filter-counts", manager.GetAsync(Requests + "/filter-counts", Ct));
        await RecordAsync("P07-missing", Requests + "/{id}/approve", PlatformJourney.PostAsync(manager,
            $"{Requests}/{Guid.NewGuid():D}/approve", new { version = 1, reason = "Pedido de ejemplo" }, Ct), HttpStatusCode.NotFound);
        await RecordAsync("P08-missing", Requests + "/{id}/reject", PlatformJourney.PostAsync(manager,
            $"{Requests}/{Guid.NewGuid():D}/reject", new { version = 1, publicReason = "Pedido de ejemplo" }, Ct), HttpStatusCode.NotFound);

        const string features = "/api/platform/tenants/{id}/features";
        var path = $"/api/platform/tenants/{tenant:D}/features";
        var initial = await RecordAsync("P12", features, manager.GetAsync(path, Ct));
        var row = Assert.Single(initial.EnumerateArray());
        Assert.Equal(TestAreaCapabilitySource.ModuleKey, row.GetProperty("key").GetString());
        Assert.Equal("Widgets de prueba", row.GetProperty("name").GetString());
        await RecordAsync("P20", features + "/{featureKey}", manager.PutAsJsonAsync($"{path}/{TestAreaCapabilitySource.ModuleKey}",
            new { enabled = true, source = "Manual", expiresOn = "2099-01-15", version = row.GetProperty("version").GetUInt32(), reason = "Alta de ejemplo" }, Ct));
        var updated = await RecordAsync("P03", Platform + "/{key}", manager.PutAsJsonAsync(
            $"{Platform}/{TestAreaCapabilitySource.ModuleKey}", new { offered = true, version = 0, reason = "Oferta de ejemplo" }, Ct));
        var offered = Assert.Single((await RecordAsync("P01-offered", Platform, manager.GetAsync(Platform, Ct))).EnumerateArray());
        Assert.True(offered.GetProperty("offered").GetBoolean());
        Assert.Equal(1, offered.GetProperty("organizationsOn").GetInt32());
        Assert.Equal(updated.GetProperty("version").GetUInt32(), offered.GetProperty("version").GetUInt32());
        Assert.Equal(op.UserId, offered.GetProperty("lastChange").GetProperty("by").GetProperty("id").GetGuid());
        await RecordAsync("P03-stale", Platform + "/{key}", manager.PutAsJsonAsync(
            $"{Platform}/{TestAreaCapabilitySource.ModuleKey}", new { offered = false, version = 0, reason = "Oferta desactualizada" }, Ct),
            HttpStatusCode.Conflict);
        await RecordRequestsAsync(owner, manager);
        examples.Publish();
    }

    private async Task RecordRequestsAsync(HttpClient owner, HttpClient manager)
    {
        const string create = Organization + "/" + TestAreaCapabilitySource.ModuleKey + "/requests";
        const string createPath = Organization + "/{key}/requests";
        var created = await RecordAsync("O03", createPath, AccountJourney.PostAsync(owner, create, new { }, Ct), HttpStatusCode.Created);
        var id = created.GetProperty("id").GetGuid();
        await RecordAsync("O03-duplicate", createPath, AccountJourney.PostAsync(owner, create, new { }, Ct), HttpStatusCode.Conflict);
        var pending = Assert.Single((await RecordAsync("O01-pending", Organization, owner.GetAsync(Organization, Ct))).EnumerateArray());
        var version = pending.GetProperty("request").GetProperty("version").GetUInt32();
        var catalog = Assert.Single((await RecordAsync("P01-pending", Platform, manager.GetAsync(Platform, Ct))).EnumerateArray());
        Assert.Equal(1, catalog.GetProperty("pendingRequests").GetInt32());
        await RecordAsync("O04", Organization + "/requests/{id}",
            owner.DeleteAsync($"{Organization}/requests/{id:D}?version={version}", Ct), HttpStatusCode.NoContent);
        await RecordAsync("O01-canceled", Organization, owner.GetAsync(Organization, Ct));

        var reopened = await RecordAsync("O03-reopen", createPath, AccountJourney.PostAsync(owner, create, new { }, Ct), HttpStatusCode.Created);
        Assert.Equal(id, reopened.GetProperty("id").GetGuid());
        await RecordAsync("O04-stale", Organization + "/requests/{id}",
            owner.DeleteAsync($"{Organization}/requests/{id:D}?version={version}", Ct), HttpStatusCode.Conflict);
        var page = await RecordAsync("P05-pending", Requests + "/paged", manager.GetAsync(Requests + "/paged", Ct));
        await RecordAsync("P06-pending", Requests + "/filter-counts", manager.GetAsync(Requests + "/filter-counts", Ct));
        var request = Assert.Single(page.GetProperty("items").EnumerateArray());
        await RecordAsync("P08-stale", Requests + "/{id}/reject", PlatformJourney.PostAsync(manager, $"{Requests}/{id:D}/reject",
            new { version, publicReason = "Respuesta desactualizada" }, Ct), HttpStatusCode.Conflict);
        await RecordAsync("P08", Requests + "/{id}/reject", PlatformJourney.PostAsync(manager, $"{Requests}/{id:D}/reject",
            new { version = request.GetProperty("version").GetUInt32(), publicReason = "Revisá la configuración" }, Ct));
        await RecordAsync("O01-rejected", Organization, owner.GetAsync(Organization, Ct));

        var again = await RecordAsync("O03-again", createPath, AccountJourney.PostAsync(owner, create, new { }, Ct), HttpStatusCode.Created);
        var next = again.GetProperty("id").GetGuid();
        var detail = Assert.Single((await RecordAsync("O01-again", Organization, owner.GetAsync(Organization, Ct))).EnumerateArray());
        await RecordAsync("P07-short", Requests + "/{id}/approve", PlatformJourney.PostAsync(manager, $"{Requests}/{next:D}/approve",
            new
            {
                version = detail.GetProperty("request").GetProperty("version").GetUInt32(),
                reason = "Fecha demasiado corta",
                expiresOn = "2099-01-14"
            }, Ct), HttpStatusCode.BadRequest);
        await RecordAsync("P07", Requests + "/{id}/approve", PlatformJourney.PostAsync(manager, $"{Requests}/{next:D}/approve",
            new
            {
                version = detail.GetProperty("request").GetProperty("version").GetUInt32(),
                reason = "Continuidad autorizada",
                expiresOn = "2099-01-31"
            }, Ct));
        var final = Assert.Single((await RecordAsync("O01-approved", Organization, owner.GetAsync(Organization, Ct))).EnumerateArray());
        Assert.Equal("2099-01-31", final.GetProperty("endsOn").GetString());
        Assert.DoesNotContain("Continuidad autorizada", final.GetRawText());
    }

    private async Task<JsonElement> RecordAsync(string name, string path, Task<HttpResponseMessage> send,
        HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var response = await send;
        Assert.Equal(expected, response.StatusCode);
        return await examples.RecordAsync(name, response.RequestMessage!.Method.Method, path, response, Ct);
    }

    private sealed record ExampleCatalog(IReadOnlyList<FeatureDefinition> All) : IFeatureCatalog;
}
