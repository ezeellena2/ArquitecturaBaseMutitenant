using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Features;

/// <summary>Una decisión en la bandeja cambia el derecho de esa organización y conserva la privacidad del motivo.</summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class PlatformModuleRequestTests
{
    private const string Organization = "/api/organization/modules";
    private const string Catalog = "/api/platform/modules";
    private const string Requests = Catalog + "/requests";
    private const string Key = "test-business";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("America/Argentina/Buenos_Aires", 3)]
    [InlineData("Europe/Madrid", -1)]
    public async Task Approval_and_rejection_check_dates_offers_versions_and_never_expose_the_operator_reason(
        string zone, int januaryUtcOffset)
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestFeatureCatalog()))));
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var member = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenantId = await OrganizationJourney.StageAsync(host, member, "Taller Córdoba", Ct, zone);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);
        using var manager = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId, [PlatformPermissions.Modules.Manage], Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);

        var offer = await OfferAsync(manager, true, 0);
        var id = await RequestAsync(owner);
        var row = await PendingAsync(manager, id);
        Assert.Equal(tenantId, row.GetProperty("tenantId").GetGuid());
        Assert.Equal(member.UserId, row.GetProperty("requestedBy").GetProperty("id").GetGuid());
        var version = row.GetProperty("version").GetUInt32();
        const string internalReason = "Motivo interno de prueba reservado para el operador";
        var today = DateOnly.FromDateTime(host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);
        var expiresOn = new DateOnly(today.Year + 1, 12, 31);
        var path = $"{Requests}/{id:D}/approve";
        using var yesterday = await PlatformJourney.PostAsync(manager, path,
            new { version, reason = internalReason, expiresOn = today.AddDays(-2) }, Ct);
        await ProblemAsync(yesterday, HttpStatusCode.BadRequest, ModuleRequestErrors.ExpiryInPastCode);
        var body = new { version, reason = internalReason, expiresOn };
        var key = Guid.NewGuid().ToString("D");
        var accepted = await ApproveAsync(manager, path, body, key);
        Assert.Equal(accepted, await ApproveAsync(manager, path, body, key));
        using var stale = await PlatformJourney.PostAsync(manager, path, body, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var visible = await owner.GetStringAsync(Organization, Ct);
        Assert.DoesNotContain(internalReason, visible);
        Assert.Contains("Approved", visible);

        var again = await RequestAsync(owner);
        var next = await PendingAsync(manager, again);
        var previous = next.GetProperty("previous");
        Assert.Equal("Approved", previous.GetProperty("state").GetString());
        Assert.Equal(internalReason, previous.GetProperty("reason").GetString());
        var current = next.GetProperty("version").GetUInt32();
        var follow = $"{Requests}/{again:D}";
        using var shorter = await PlatformJourney.PostAsync(manager, follow + "/approve",
            new { version = current, reason = internalReason, expiresOn = today.AddDays(10) }, Ct);
        await ProblemAsync(shorter, HttpStatusCode.BadRequest, ModuleRequestErrors.ExpiryShortensCode);
        await OfferAsync(manager, false, offer);
        using var stopped = await PlatformJourney.PostAsync(manager, follow + "/approve", new { version = current, reason = internalReason }, Ct);
        await ProblemAsync(stopped, HttpStatusCode.Conflict, ModuleRequestErrors.NotAllowedCode);
        var decision = await PendingAsync(manager, again);
        Assert.Equal("reject", Assert.Single(decision.GetProperty("can").EnumerateArray()).GetString());
        const string publicReason = "Todavía no podemos ampliarlo";
        using var rejected = await PlatformJourney.PostAsync(manager, follow + "/reject", new { version = current, publicReason }, Ct);
        await SavedVersion.ReadAsync(rejected, Ct);
        using var result = await owner.GetFromJsonAsync<JsonDocument>(Organization + "?key=" + Key, Ct);
        var item = Assert.Single(result!.RootElement.EnumerateArray());
        Assert.Equal("On", item.GetProperty("state").GetString());
        Assert.Equal(publicReason, item.GetProperty("request").GetProperty("publicReason").GetString());
        Assert.DoesNotContain(internalReason, item.GetRawText());
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var grant = await db.TenantFeatures.AsNoTracking().SingleAsync(grant => grant.TenantId == tenantId && grant.FeatureKey == Key, Ct);
        Assert.Equal(TenantFeatureSource.Approved, grant.Source);
        Assert.Equal(expiresOn, grant.ExpiresOn);
        var midnight = new DateTime(expiresOn.Year + 1, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(januaryUtcOffset);
        Assert.Equal(midnight, grant.ExpiresAtUtc);
        Assert.True(grant.IsEnabledAt(midnight.AddMinutes(-1)));
        Assert.False(grant.IsEnabledAt(midnight));
        Assert.False(grant.IsEnabledAt(midnight.AddMinutes(1)));
        using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId);
        var decisions = await db.Set<AuditEntry>().AsNoTracking().Where(entry => entry.EntityType == nameof(ModuleRequest)
            && (entry.EntityId == id || entry.EntityId == again) && entry.ActorKind == AuditActorKind.PlatformOperator)
            .Select(entry => entry.Changes).ToArrayAsync(Ct);
        Assert.Equal(2, decisions.Length);
        Assert.All(decisions, data => Assert.DoesNotContain(internalReason, data));
        Assert.Contains(decisions, data => data.Contains("publicReason", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Editing_the_sheet_invalidates_a_pending_decision_and_closing_cancels_it()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var host = isolated.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IFeatureCatalog>(new TestFeatureCatalog()))));
        using var owner = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var member = await AccountJourney.RegisterAsync(host, owner, Ct);
        var tenantId = await OrganizationJourney.StageAsync(host, member, "Taller Córdoba", Ct);
        await AccountJourney.AuthorizeAsync(owner, "business", Ct, tenantId);
        using var manager = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var op = await AccountJourney.RegisterAsync(host, manager, Ct);
        await PlatformOperators.GrantAsync(host.Services, op.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(manager, "platform", Ct);
        await OfferAsync(manager, true, 0);
        var id = await RequestAsync(owner);
        var original = (await PendingAsync(manager, id)).GetProperty("version").GetUInt32();
        var tenant = $"/api/platform/tenants/{tenantId:D}";
        var feature = tenant + "/features/" + Key;
        using var off = await manager.PutAsJsonAsync(feature,
            new { enabled = false, source = "Manual", version = 0, reason = "Apagar desde la ficha" }, Ct);
        var grantVersion = await SavedVersion.ReadAsync(off, Ct);
        var path = $"{Requests}/{id:D}/approve";
        using var stale = await PlatformJourney.PostAsync(manager, path, new { version = original, reason = "Decisión vieja" }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var version = (await PendingAsync(manager, id)).GetProperty("version").GetUInt32();
        Assert.NotEqual(original, version);

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var current = await db.Tenants.AsNoTracking().Where(row => row.Id == tenantId).Select(row => row.Version).SingleAsync(Ct);
        using var suspend = await PlatformJourney.PostAsync(manager, tenant + "/suspend", new { version = current, reason = "Suspender" }, Ct);
        var suspended = await SavedVersion.ReadAsync(suspend, Ct);
        var pending = await PendingAsync(manager, id);
        Assert.Equal("reject", Assert.Single(pending.GetProperty("can").EnumerateArray()).GetString());
        using var denied = await PlatformJourney.PostAsync(manager, path, new { version, reason = "Sin reactivar" }, Ct);
        await ProblemAsync(denied, HttpStatusCode.Conflict, ModuleRequestErrors.OrganizationUnavailableCode);
        using var enable = await manager.PutAsJsonAsync(feature,
            new { enabled = true, source = "Manual", version = grantVersion, reason = "Volver a prender" }, Ct);
        await ProblemAsync(enable, HttpStatusCode.Conflict, ModuleRequestErrors.OrganizationUnavailableCode);
        using var close = await PlatformJourney.PostAsync(manager, tenant + "/close", new { version = suspended, reason = "Cierre" }, Ct);
        await SavedVersion.ReadAsync(close, Ct);
        var request = await db.ModuleRequests.AsNoTracking().SingleAsync(row => row.Id == id, Ct);
        Assert.Equal(ModuleRequestState.Canceled, request.State);
        var closed = await db.SecurityEvents.AsNoTracking().SingleAsync(row =>
            row.TargetTenantId == tenantId && row.Type == SecurityEventType.OrganizationClosed, Ct);
        using var evidence = JsonDocument.Parse(closed.Changes);
        Assert.Equal(1, evidence.RootElement.GetProperty("modules.pendingRequests").GetProperty("before").GetInt32());
        Assert.False(await db.TenantFeatures.AnyAsync(row => row.TenantId == tenantId && row.FeatureKey == Key && row.Enabled, Ct));
    }

    private static async Task<uint> ApproveAsync(HttpClient manager, string path, object body, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        using var response = await manager.SendAsync(request, Ct);
        return await SavedVersion.ReadAsync(response, Ct);
    }

    private static async Task<uint> OfferAsync(HttpClient manager, bool offered, uint version)
    {
        using var response = await manager.PutAsJsonAsync(Catalog + "/" + Key, new { offered, version, reason = "Cambio de oferta" }, Ct);
        return await SavedVersion.ReadAsync(response, Ct);
    }

    private static async Task<Guid> RequestAsync(HttpClient owner)
    {
        using var response = await AccountJourney.PostAsync(owner, Organization + "/" + Key + "/requests", new { }, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        using var json = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        return json!.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> PendingAsync(HttpClient manager, Guid id)
    {
        const string filter = "?search=cordoba&status=Pending&key=" + Key;
        using var counts = await manager.GetFromJsonAsync<JsonDocument>(Requests + "/filter-counts" + filter, Ct);
        using var page = await manager.GetFromJsonAsync<JsonDocument>(Requests + "/paged" + filter, Ct);
        Assert.Equal(1, counts!.RootElement.GetProperty("total").GetInt32());
        Assert.Equal(1, page!.RootElement.GetProperty("totalCount").GetInt32());
        var row = Assert.Single(page.RootElement.GetProperty("items").EnumerateArray());
        Assert.Equal(id, row.GetProperty("id").GetGuid());
        return row.Clone();
    }

    private static async Task ProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(code, problem!.RootElement.GetProperty("code").GetString());
    }
}
