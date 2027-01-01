using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy.ReportDatasetJourney;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>H4. Dos ámbitos y un incidente global con una sola huella, sin arrancar la captura real.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskIncidentPersistenceTests(ApiFactory factory)
{
    private const string Root = "/api/organization/helpdesk/";
    internal const string Hidden = "TechnicalOnlyToken";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Scoped_incidents_hide_diagnostics_before_paging_counting_and_reporting()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var a = Client(host);
        using var b = Client(host);
        var first = await EnableAsync(host, a);
        var second = await EnableAsync(host, b);
        var key = Guid.CreateVersion7().ToString("N");
        var now = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        foreach (var id in new Guid?[] { first, second, null })
            Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(host, id, key, now));

        var page = await a.GetFromJsonAsync<JsonElement>(Root + "requests?limit=1", Ct);
        Assert.Equal(1, page.GetProperty("totalCount").GetInt32());
        var item = Assert.Single(page.GetProperty("items").EnumerateArray());
        var idA = item.GetProperty("id").GetGuid();
        var summary = item.GetProperty("systemFailure");
        Assert.Equal(3, summary.EnumerateObject().Count());
        var reference = summary.GetProperty("reference").GetString();
        Assert.DoesNotContain(Hidden, page.GetRawText());
        await CountAsync(a, "requests?search=" + reference, 1);
        await CountAsync(a, "requests?search=" + Hidden, 0);
        await CountAsync(a, "own-requests", 0);
        await CountAsync(b, "requests?search=" + reference, 0);
        var detail = await a.GetFromJsonAsync<JsonElement>(Root + "incidents/" + idA, Ct);
        Assert.Equal(summary.GetRawText(), detail.GetRawText());
        using var foreign = await b.GetAsync(Root + "incidents/" + idA, Ct);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var denied = await a.GetAsync("/api/platform/helpdesk/incidents/" + idA, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await AssertReportAsync(host, first);
        await using var read = host.Services.CreateAsyncScope();
        var db = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Equal(3, await db.Set<HelpdeskIncident>().CountAsync(x => x.Fingerprint == key, Ct));
        var reader = read.ServiceProvider.GetRequiredService<IHelpdeskFailureReader>();
        var technical = await reader.FindIncidentAsync(idA, Ct);
        Assert.Equal(Hidden, technical?.Diagnosis.Category);
        Assert.Equal(first, technical?.Incident.OrganizationId);
    }

    [Fact]
    public async Task Two_simultaneous_repeats_after_resolution_reopen_only_once_and_update_the_summary()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = Client(host);
        var tenant = await EnableAsync(host, client);
        var key = Guid.CreateVersion7().ToString("N");
        var now = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var first = await Task.WhenAll(CaptureAsync(host, tenant, key, now), CaptureAsync(host, tenant, key, now));
        Assert.Single(first, x => x == HelpdeskFailureAction.Create);
        Assert.Single(first, x => x == HelpdeskFailureAction.Count);
        var resolution = Guid.CreateVersion7();
        await using (var close = host.Services.CreateAsyncScope())
        {
            var db = close.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var uow = close.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var result = await uow.ExecuteInTransactionAsync(async token =>
            {
                var row = await db.Set<HelpdeskIncident>().SingleAsync(x => x.OrganizationId == tenant && x.Fingerprint == key, token);
                row.Resolve(resolution, now.AddMinutes(1));
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(result.IsSuccess);
        }
        var again = await Task.WhenAll(CaptureAsync(host, tenant, key, now.AddMinutes(2)),
            CaptureAsync(host, tenant, key, now.AddMinutes(3)));
        Assert.Single(again, x => x == HelpdeskFailureAction.Reopen);
        Assert.Single(again, x => x == HelpdeskFailureAction.Count);
        await using var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var incident = await context.Set<HelpdeskIncident>().SingleAsync(x => x.OrganizationId == tenant && x.Fingerprint == key, Ct);
        Assert.Equal(4, incident.Occurrences);
        Assert.Equal(resolution, incident.ReopenedResolution);
        var visible = await context.Set<HelpdeskIncidentSummary>().SingleAsync(x => x.Id == incident.Id, Ct);
        Assert.Equal(HelpdeskRequestStatus.InProgress, visible.Status);
    }

    private static async Task AssertReportAsync(WebApplicationFactory<Program> host, Guid tenant)
    {
        await using var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        var report = await scope.ServiceProvider.GetRequiredService<IReportExecutor>().RunAsync(
            Query("helpdesk_requests", [], ["origin"]), new ReportRun(50), Ct);
        Assert.True(report.IsSuccess);
        Assert.Equal([("System", 1m)], Pairs(report.Value));
        Assert.Empty(report.Value.SubjectUserIds);
    }

    internal static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    internal static async Task<Guid> EnableAsync(WebApplicationFactory<Program> host, HttpClient client) =>
        await HelpdeskRequestPersistenceTests.EnableAsync(host, client, await AccountJourney.RegisterAsync(host, client, Ct), "Sistema");

    private static async Task CountAsync(HttpClient client, string path, int count)
    {
        var page = await client.GetFromJsonAsync<JsonElement>(Root + path, Ct);
        Assert.Equal(count, page.GetProperty("totalCount").GetInt32());
        Assert.DoesNotContain(Hidden, page.GetRawText());
    }

    internal static async Task<HelpdeskFailureAction> CaptureAsync(WebApplicationFactory<Program> host, Guid? tenant,
        string key, DateTime now)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (tenant.HasValue) services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant.Value, TenantKind.Business);
        var result = await services.GetRequiredService<IHelpdeskFailureService>()
            .ConsumeAsync(new(new(tenant, key), now, Hidden, 42, "PrivateType", null), Ct);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);
        return result.Value;
    }
}
