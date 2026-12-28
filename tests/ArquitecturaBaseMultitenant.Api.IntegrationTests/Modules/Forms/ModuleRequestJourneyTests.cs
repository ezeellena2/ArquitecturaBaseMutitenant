using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

/// <summary>Dos organizaciones homónimas piden Formularios y solo la aprobada llega a crear y consultar su catálogo.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class ModuleRequestJourneyTests
{
    private const string Modules = "/api/organization/modules";
    private const string Ask = Modules + "/forms/requests";
    private const string Platform = "/api/platform/modules";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Offer_approve_use_reject_withdraw_disable_and_request_again_in_separate_organizations()
    {
        await using var host = new ApiFactory();
        await host.InitializeAsync();
        using var first = FormsTestData.Client(host);
        using var second = FormsTestData.Client(host);
        using var manager = FormsTestData.Client(host);
        var tenant = await RegisterOwnerAsync(host, first);
        var other = await RegisterOwnerAsync(host, second);
        Assert.NotEqual(tenant, other);
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId,
            [PlatformPermissions.Modules.Manage, PlatformPermissions.Tenants.Manage], Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);

        var offer = await OfferAsync(manager, true, 0);
        var request = await AskAsync(first);
        var denied = await AskAsync(second);
        Assert.NotEqual(request.Id, denied.Id);
        using var foreign = await second.DeleteAsync($"{Modules}/requests/{request.Id:D}?version={request.Version}", Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);

        var expiresOn = DateOnly.FromDateTime(host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime).AddDays(30);
        using var granted = await PlatformJourney.PostAsync(manager, $"{Platform}/requests/{request.Id:D}/approve",
            new { request.Version, reason = "Prueba de Formularios", expiresOn }, Ct);
        granted.EnsureSuccessStatusCode();
        var active = await ReadAsync(first);
        Assert.Equal(OrganizationModuleState.On, active.State);
        Assert.Equal(expiresOn, active.EndsOn);
        Assert.Equal(ModuleSource.Request, Assert.Single(active.Sources).Source);

        using var created = await AccountJourney.PostAsync(first, FormsTestData.Catalogs,
            new { name = "Proyectos", source = "Manual" }, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        using var body = await created.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        var catalog = body!.RootElement.GetProperty("catalog").GetProperty("id").GetGuid();
        var path = $"{FormsTestData.Catalogs}/{catalog:D}";
        using var hidden = await second.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

        const string publicReason = "Falta la autorización";
        using var rejected = await PlatformJourney.PostAsync(manager, $"{Platform}/requests/{denied.Id:D}/reject",
            new { denied.Version, publicReason }, Ct);
        rejected.EnsureSuccessStatusCode();
        var result = await ReadAsync(second);
        Assert.Equal(OrganizationModuleState.Rejected, result.State);
        Assert.Equal(publicReason, result.Request!.PublicReason);

        var withdrawn = await OfferAsync(manager, false, offer);
        Assert.False((await ReadAsync(first)).Offered);
        using var accessible = await first.GetAsync(path, Ct);
        accessible.EnsureSuccessStatusCode();
        using var blocked = await AccountJourney.PostAsync(second, Ask, new { }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, blocked.StatusCode);

        var features = $"/api/platform/tenants/{tenant:D}/features";
        using var detail = await manager.GetFromJsonAsync<JsonDocument>(features, Ct);
        var row = detail!.RootElement.EnumerateArray().Single(item => item.GetProperty("key").GetString() == "forms");
        using var disabled = await manager.PutAsJsonAsync(features + "/forms", new
        {
            enabled = false,
            source = "Manual",
            reason = "Terminó la prueba",
            version = row.GetProperty("version").GetUInt32(),
            approvedVersion = row.GetProperty("approvedVersion").GetUInt32(),
        }, Ct);
        disabled.EnsureSuccessStatusCode();
        using var unavailable = await first.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, unavailable.StatusCode);
        var stopped = await ReadAsync(first);
        Assert.Equal(OrganizationModuleState.Off, stopped.State);
        Assert.Equal(ModuleEndReason.Platform, stopped.EndedBy);
        Assert.Empty(stopped.Can);

        await OfferAsync(manager, true, withdrawn);
        var next = await AskAsync(first);
        Assert.NotEqual(request.Id, next.Id);
        Assert.Equal(denied.Id, (await ReadAsync(second)).Request!.Id);
    }

    private static async Task<Guid> RegisterOwnerAsync(ApiFactory host, HttpClient client)
    {
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(host, owner, "Cooperativa Sur", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return tenantId;
    }

    private static async Task<uint> OfferAsync(HttpClient manager, bool offered, uint version)
    {
        using var response = await manager.PutAsJsonAsync(Platform + "/forms",
            new { offered, version, reason = "Prueba abierta a las organizaciones" }, Ct);
        return await SavedVersion.ReadAsync(response, Ct);
    }

    private static async Task<OrganizationModuleRequestResponse> AskAsync(HttpClient client)
    {
        Assert.Contains("request", (await ReadAsync(client)).Can);
        using var response = await AccountJourney.PostAsync(client, Ask, new { }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var requested = await response.Content.ReadFromJsonAsync<ModuleRequestedResponse>(Ct);
        var row = await ReadAsync(client);
        Assert.Equal(OrganizationModuleState.Requested, row.State);
        Assert.Equal(requested!.Id, row.Request!.Id);
        return row.Request;
    }

    private static async Task<OrganizationModuleResponse> ReadAsync(HttpClient client) =>
        Assert.Single((await client.GetFromJsonAsync<OrganizationModuleResponse[]>(Modules + "?key=forms", Options, Ct))!);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}
