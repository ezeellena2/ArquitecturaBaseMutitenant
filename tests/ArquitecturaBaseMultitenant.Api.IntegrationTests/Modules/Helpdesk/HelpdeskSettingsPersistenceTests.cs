using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Dos copias comparten los topes de Plataforma, la versión y los eventos de cada cambio confirmado.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskSettingsPersistenceTests(ApiFactory factory)
{
    private const string Settings = "/api/platform/helpdesk/settings";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static UpdateHelpdeskSettingsRequest Change => new(24, 3, 8, 150, 400, 0, "Ajustar topes de Soporte");

    [Fact]
    public async Task Anonymous_users_and_inbox_operators_cannot_read_or_change_platform_limits()
    {
        using var host = HelpdeskTestHost.Installed(factory);
        using var client = Client(host);
        using var anonymousRead = await client.GetAsync(Settings, Ct);
        using var anonymousWrite = await client.PutAsJsonAsync(Settings, Change, Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousRead.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousWrite.StatusCode);

        await AuthorizeAsync(host, client, PlatformPermissions.Helpdesk.Read);
        using var deniedRead = await client.GetAsync(Settings, Ct);
        using var deniedWrite = await client.PutAsJsonAsync(Settings, Change, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, deniedRead.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, deniedWrite.StatusCode);
    }

    [Fact]
    public async Task Concurrent_first_edits_and_stale_updates_do_not_overwrite_limits_or_record_failed_changes()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var host = HelpdeskTestHost.Installed(isolated);
        var hold = new CommitHold(db => db.ChangeTracker.Entries<HelpdeskSettings>().Any());
        using var replica = host.WithWebHostBuilder(hold.Install);
        using var first = Client(replica);
        using var second = Client(host);
        var a = await AuthorizeAsync(replica, first, PlatformPermissions.Settings.Manage);
        var b = await AuthorizeAsync(host, second, PlatformPermissions.Settings.Manage);

        var defaults = new HelpdeskSettingsResponse(10, 5, 5, 90, 365, 0);
        Assert.Equal(defaults, await first.GetFromJsonAsync<HelpdeskSettingsResponse>(Settings, Ct));
        Assert.Equal(defaults, await second.GetFromJsonAsync<HelpdeskSettingsResponse>(Settings, Ct));
        using var invalid = await second.PutAsJsonAsync(Settings, Change with
        {
            ClosedRetentionDays = 300,
            InactiveRetentionDays = 200,
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var competing = Change with { RequestsPerHour = 12, Reason = "Otra propuesta" };
        var (saved, refused) = await hold.RaceAsync(replica.Services,
            () => first.PutAsJsonAsync(Settings, Change, Ct),
            () => second.PutAsJsonAsync(Settings, competing, Ct), Ct);
        using var created = await saved;
        using var rejected = await refused;
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        await AssertConflictAsync(rejected);
        var initial = await created.Content.ReadFromJsonAsync<HelpdeskSettingsResponse>(Ct);
        Assert.NotNull(initial);
        Assert.NotEqual(0u, initial.Version);
        Assert.Equal(new HelpdeskSettingsResponse(24, 3, 8, 150, 400, initial.Version), initial);
        Assert.Equal(initial, await second.GetFromJsonAsync<HelpdeskSettingsResponse>(Settings, Ct));

        using var edited = await second.PutAsJsonAsync(Settings, competing with { Version = initial.Version }, Ct);
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        var current = await edited.Content.ReadFromJsonAsync<HelpdeskSettingsResponse>(Ct);
        Assert.NotNull(current);
        Assert.NotEqual(initial.Version, current.Version);
        Assert.Equal(initial with { RequestsPerHour = 12, Version = current.Version }, current);
        using var stale = await first.PutAsJsonAsync(Settings, Change with { Version = initial.Version }, Ct);
        await AssertConflictAsync(stale);
        Assert.Equal(current, await first.GetFromJsonAsync<HelpdeskSettingsResponse>(Settings, Ct));

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var events = await db.SecurityEvents.AsNoTracking().Where(row => row.Type == SecurityEventType.PlatformSettingsChanged
            && (row.ActorId == a || row.ActorId == b)).ToListAsync(Ct);
        Assert.Equal(Change.Reason, Assert.Single(events, row => row.ActorId == a).Reason);
        var changed = Assert.Single(events, row => row.ActorId == b);
        Assert.Equal(competing.Reason, changed.Reason);
        using var diff = JsonDocument.Parse(changed.Changes);
        var requests = diff.RootElement.GetProperty("helpdeskRequestsPerHour");
        Assert.Equal(24, requests.GetProperty("before").GetInt32());
        Assert.Equal(12, requests.GetProperty("after").GetInt32());
    }

    private static async Task AssertConflictAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("General.ConcurrencyConflict", problem.GetProperty("code").GetString());
    }

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    internal static async Task<Guid> AuthorizeAsync(WebApplicationFactory<Program> host, HttpClient client, string permission)
    {
        var account = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(host.Services, account.UserId, [permission], Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);
        return account.UserId;
    }
}
