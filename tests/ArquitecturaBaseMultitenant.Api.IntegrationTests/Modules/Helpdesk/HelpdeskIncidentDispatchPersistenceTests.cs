using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk.HelpdeskIncidentPersistenceTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Dos servidores comparten el cupo y la salida de cada episodio. Solo se inyectan lecturas sintéticas.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskIncidentDispatchPersistenceTests(ApiFactory factory)
{
    private const string Settings = "/api/platform/helpdesk/settings";
    private const string Incidents = "/api/platform/helpdesk/incidents";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET " + Incidents)]
    public async Task Incidents_load_ten_or_one_hundred_rows_with_the_same_query_count()
    {
        // Las 50 filas globales del lote agotarían el cupo diario de Plataforma de la colección.
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var installed = HelpdeskTestHost.Installed(isolated);
        var recorder = new RequestSqlRecorder();
        using var host = recorder.Attach(installed);
        using var reader = Client(host);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(host, reader, PlatformPermissions.Helpdesk.Read);
        using var owner = Client(host);
        var tenant = await EnableAsync(host, owner);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            for (var i = 0; i <= ConstantQueryCount.Rows * 10; i++)
                db.Add(HelpdeskIncident.Create(i % 2 == 0 ? tenant : null, Guid.CreateVersion7().ToString("N"),
                    now.AddSeconds(-i), now, Hidden, 42, null));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);

        var first = await reader.GetFromJsonAsync<JsonElement>($"{Incidents}?limit=1", Ct);
        var cursor = first.GetProperty("nextCursor").GetString();
        Assert.False(string.IsNullOrEmpty(cursor));
        var path = $"{Incidents}?after={Uri.EscapeDataString(cursor)}";
        await ConstantQueryCount.AssertAsync(recorder, "GET " + Incidents,
            size => ConstantQueryCount.GetPageAsync(reader, path, size, Ct, sizeParameter: "limit"));

        var globalId = await db.Set<HelpdeskIncident>().Where(x => x.OrganizationId == null)
            .OrderBy(x => x.Id).Select(x => x.Id).FirstAsync(Ct);
        using var shared = HelpdeskTestHost.Installed(factory);
        await using var sharedScope = shared.Services.CreateAsyncScope();
        var sharedDb = sharedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.False(await sharedDb.Set<HelpdeskIncident>().AnyAsync(x => x.Id == globalId, Ct));
    }

    [Fact]
    public async Task Only_one_replica_can_begin_a_comment_and_the_other_recovers_the_same_reference()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var replica = HelpdeskTestHost.Installed(factory);
        using var client = Client(host);
        using var other = Client(replica);
        var tenant = await EnableAsync(host, client);
        var foreign = await EnableAsync(replica, other);
        var key = Guid.CreateVersion7().ToString("N");
        var start = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-10);
        Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(host, tenant, key, start));
        var id = await FindAsync(host, key, tenant);
        await using var first = Enter(host, tenant);
        await using var second = Enter(replica, tenant);
        await using var wrong = Enter(replica, foreign);
        Assert.Null((await Service(wrong).ClaimAsync(id, Ct)).Value);
        Assert.Null((await Service(first).ClaimPlatformAsync(id, Ct)).Value);
        var pair = await Task.WhenAll(Service(first).ClaimAsync(id, Ct), Service(second).ClaimAsync(id, Ct));
        var claim = Assert.Single(pair, x => x.Value is not null).Value!;
        var (owner, next) = pair[0].Value is not null ? (Service(first), Service(second)) : (Service(second), Service(first));
        Assert.Equal(HelpdeskFailureAction.Count, await CaptureAsync(replica, tenant, key, start.AddMinutes(3)));
        var episode = Guid.CreateVersion7();
        var work = (await owner.ObserveAsync(claim, "61234", episode, start.AddMinutes(1), Ct)).Value;
        Assert.NotNull(work);
        Assert.NotNull(work.MessageId);
        Assert.Equal(2, work.Occurrences);
        Assert.Null((await Service(wrong).BeginCommentAsync(work, Ct)).Value);
        Assert.False((await Service(wrong).BeginReopenAsync(work, Ct)).Value);
        Assert.True((await owner.BeginReopenAsync(work, Ct)).Value);
        Assert.False((await owner.BeginReopenAsync(work, Ct)).Value);
        Assert.NotNull((await owner.BeginCommentAsync(work, Ct)).Value);
        Assert.Null((await owner.BeginCommentAsync(work, Ct)).Value);
        Assert.True((await owner.FinishAsync(work, false, Ct)).IsSuccess);
        var retry = (await next.ClaimAsync(id, Ct)).Value!;
        Assert.Equal("61234", retry.JiraId);
        Assert.Equal(work.MessageId, retry.MessageId);
        Assert.True(retry.CheckOnly);
        Assert.True((await owner.FinishAsync(work, true, Ct)).IsSuccess);
        var open = (await next.ObserveAsync(retry, "61234", null, null, Ct)).Value!;
        Assert.True(open.CheckOnly);
        Assert.Null((await next.BeginCommentAsync(open, Ct)).Value);
        Assert.True((await next.FinishAsync(open, true, Ct)).IsSuccess);
        var final = (await owner.ClaimAsync(id, Ct)).Value!;
        Assert.Null(final.MessageId);
        Assert.Null((await owner.ObserveAsync(final, "61234", episode, start.AddMinutes(1), Ct)).Value);
        var db = first.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var summary = await db.Set<HelpdeskIncidentSummary>().AsNoTracking().SingleAsync(x => x.Id == id, Ct);
        Assert.Equal(HelpdeskRequestStatus.InProgress, summary.Status);
    }

    [Fact]
    public async Task One_configured_creation_per_utc_day_and_scope_allows_repeats_and_keeps_diagnosis_private()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var host = HelpdeskTestHost.Installed(isolated);
        using var replica = HelpdeskTestHost.Installed(isolated);
        using var manager = Client(host);
        using var reader = Client(replica);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(host, manager, PlatformPermissions.Settings.Manage);
        await HelpdeskSettingsPersistenceTests.AuthorizeAsync(replica, reader, PlatformPermissions.Helpdesk.Read);
        var limit = new UpdateHelpdeskSettingsRequest(10, 5, 5, 90, 365, 0, "Cupo por ámbito", DailyIncidentLimit: 1);
        using var invalid = await manager.PutAsJsonAsync(Settings, limit with { Reason = " " }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var saved = await manager.PutAsJsonAsync(Settings, limit, Ct);
        saved.EnsureSuccessStatusCode();
        var settings = await saved.Content.ReadFromJsonAsync<HelpdeskSettingsResponse>(Ct);
        Assert.Equal(1, settings!.DailyIncidentLimit);
        using var stale = await manager.PutAsJsonAsync(Settings, limit with { DailyIncidentLimit = 42 }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var a = Client(host);
        using var b = Client(replica);
        var first = await EnableAsync(host, a);
        var second = await EnableAsync(replica, b);
        var day = DateTime.UnixEpoch.AddDays(1);
        var key = Guid.CreateVersion7().ToString("N");
        foreach (var scope in new Guid?[] { first, second, null })
        {
            Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(host, scope, key, day));
            Assert.Equal(HelpdeskFailureAction.QuotaExceeded, await CaptureAsync(replica, scope, key + "b", day));
            Assert.Equal(HelpdeskFailureAction.Count, await CaptureAsync(replica, scope, key, day));
            Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(replica, scope, key + "b", day.AddDays(1)));
        }
        var global = await FindAsync(host, key, null);
        await using var business = Enter(host, first);
        Assert.Null((await Service(business).ClaimAsync(global, Ct)).Value);
        Assert.Null((await Service(business).ClaimPlatformAsync(global, Ct)).Value);
        using var denied = await manager.GetAsync($"{Incidents}/{global}", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var detail = await reader.GetFromJsonAsync<JsonElement>($"{Incidents}/{global}", Ct);
        var incident = detail.GetProperty("incident");
        Assert.Equal(global, incident.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.String, incident.GetProperty("status").ValueKind);
        Assert.False(incident.TryGetProperty("organizationId", out var scopeId) && scopeId.ValueKind != JsonValueKind.Null);
        Assert.Equal(2, incident.GetProperty("occurrences").GetInt64());
        Assert.Equal(Hidden, detail.GetProperty("diagnosis").GetProperty("category").GetString());
        Assert.DoesNotContain(Hidden, await reader.GetStringAsync(Incidents, Ct));
        var own = await FindAsync(host, key, first);
        Assert.DoesNotContain(Hidden, await a.GetStringAsync($"/api/organization/helpdesk/incidents/{own}", Ct));
    }

    [Fact]
    public async Task Global_link_survives_lost_ack_and_reopens_once_per_resolution_without_business_projection()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var replica = HelpdeskTestHost.Installed(factory);
        var start = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime.AddMinutes(-20);
        var key = Guid.CreateVersion7().ToString("N");
        Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(host, null, key, start));
        var id = await FindAsync(host, key, null);
        await using var first = host.Services.CreateAsyncScope();
        await using var second = replica.Services.CreateAsyncScope();
        var owner = Service(first);
        var next = Service(second);
        Assert.Null((await owner.ClaimAsync(id, Ct)).Value);
        var claim = (await owner.ClaimPlatformAsync(id, Ct)).Value!;
        Assert.True(claim.Target.IsPlatform);
        Assert.Equal($"S-{id:N}", claim.Target.Reference);
        Assert.True((await owner.BeginCreateAsync(claim, Ct)).Value);
        Assert.Null((await next.ClaimPlatformAsync(id, Ct)).Value);
        Assert.True((await owner.FinishAsync(claim, false, Ct)).IsSuccess);
        var retry = (await next.ClaimPlatformAsync(id, Ct)).Value!;
        Assert.False((await next.BeginCreateAsync(retry, Ct)).Value);
        const string jiraId = "87111";
        Guid? previous = null;
        foreach (var offset in new[] { 2, 6 })
        {
            var close = start.AddMinutes(offset);
            var episode = Guid.CreateVersion7();
            Assert.Null((await next.ObserveAsync(retry, jiraId, episode, close, Ct)).Value);
            var db = second.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var closed = await db.Set<HelpdeskIncident>().AsNoTracking().SingleAsync(x => x.Id == id, Ct);
            Assert.Equal(HelpdeskRequestStatus.Resolved, closed.Status);
            Assert.False(closed.SummaryPending);
            var again = await Task.WhenAll(CaptureAsync(host, null, key, close.AddMinutes(1)),
                CaptureAsync(replica, null, key, close.AddMinutes(2)));
            Assert.Single(again, x => x == HelpdeskFailureAction.Reopen);
            Assert.Single(again, x => x == HelpdeskFailureAction.Count);
            var pending = (await owner.ClaimPlatformAsync(id, Ct)).Value!;
            Assert.Equal(jiraId, pending.JiraId);
            Assert.Equal(episode, pending.ReopenedResolution);
            Assert.NotNull(pending.MessageId);
            Assert.NotEqual(previous, pending.MessageId);
            previous = pending.MessageId;
            var send = (await owner.ObserveAsync(pending, jiraId, episode, close, Ct)).Value!;
            Assert.True((await owner.BeginReopenAsync(send, Ct)).Value);
            Assert.True((await owner.FinishAsync(send, false, Ct)).IsSuccess);
            var recover = (await next.ClaimPlatformAsync(id, Ct)).Value!;
            var stale = (await next.ObserveAsync(recover, jiraId, episode, close, Ct)).Value!;
            Assert.False((await next.BeginReopenAsync(stale, Ct)).Value);
            var opened = (await next.ObserveAsync(stale, jiraId, null, null, Ct)).Value!;
            Assert.NotNull((await next.BeginCommentAsync(opened, Ct)).Value);
            Assert.True((await next.FinishAsync(opened, true, Ct)).IsSuccess);
            retry = (await next.ClaimPlatformAsync(id, Ct)).Value!;
            Assert.Null(retry.MessageId);
        }
        Assert.Equal(5, retry.Occurrences);
        Assert.Null((await next.ObserveAsync(retry, jiraId, null, null, Ct)).Value);
    }

    private static async Task<Guid> FindAsync(WebApplicationFactory<Program> host, string key, Guid? tenant)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<HelpdeskIncident>()
            .Where(x => x.Fingerprint == key && x.OrganizationId == tenant).Select(x => x.Id).SingleAsync(Ct);
    }

    private static AsyncServiceScope Enter(WebApplicationFactory<Program> host, Guid id)
    {
        var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(id, TenantKind.Business);
        return scope;
    }

    private static IHelpdeskIncidentDispatchService Service(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<IHelpdeskIncidentDispatchService>();
}
