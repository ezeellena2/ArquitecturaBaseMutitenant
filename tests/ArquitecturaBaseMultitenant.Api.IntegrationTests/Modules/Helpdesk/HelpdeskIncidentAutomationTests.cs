using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk.HelpdeskIncidentPersistenceTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>El arranque de una segunda copia recupera el pendiente con el trabajo diario, sin invocar el paso de Jira a mano.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskIncidentAutomationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_daily_pass_recovers_the_commit_and_reopens_once_after_each_resolution()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new HelpdeskIncidentSimulation { Hidden = true };
        using var offline = HelpdeskTestHost.Installed(database);
        using var first = Start(database, jira);
        using var second = Start(database, jira);
        var key = Guid.CreateVersion7().ToString("N");
        var start = TimeProvider.System.GetUtcNow().UtcDateTime.AddHours(-3);
        Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(offline, null, key, start));
        Assert.Equal(0, jira.Creates);
        await DailyAsync(first);
        Assert.Equal(1, jira.Creates);
        Assert.Null((await ReadAsync(first, key)).JiraId);
        await DailyAsync(second);
        Assert.Equal(1, jira.Creates);
        jira.Hidden = false;
        await DailyAsync(second);
        var linked = await ReadAsync(first, key);
        Assert.NotNull(linked.JiraId);
        for (var episode = 1; episode <= 2; episode++)
        {
            var at = start.AddHours(episode);
            jira.Close(linked.Reference, at);
            await DailyAsync(first);
            var closed = await ReadAsync(second, key);
            Assert.Equal(HelpdeskRequestStatus.Resolved, closed.Status);
            Assert.Equal(StoredInstant.Truncate(at), closed.ClosedAtUtc);
            jira.ActionAtUtc = at.AddMinutes(1);
            Assert.Equal(HelpdeskFailureAction.Reopen, await CaptureAsync(second, null, key, at.AddMinutes(1)));
            Assert.Equal(episode, jira.Reopens);
            Assert.Equal(episode, jira.Comments);
            Assert.Equal(HelpdeskFailureAction.Count, await CaptureAsync(first, null, key, at.AddMinutes(2)));
            await DailyAsync(second);
            Assert.Null((await ReadAsync(first, key)).PendingMessageId);
            Assert.Equal((1, episode, episode), (jira.Creates, jira.Reopens, jira.Comments));
        }
    }

    [Fact]
    public async Task Post_commit_uses_the_correct_scope_and_never_creates_a_platform_ticket_for_an_organization()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        var jira = new HelpdeskIncidentSimulation();
        using var host = Start(database, jira);
        using var client = Client(host);
        var tenant = await EnableAsync(host, client);
        var key = Guid.CreateVersion7().ToString("N");
        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(host, tenant, key, now));
        Assert.Equal((1, 0), (jira.Lookups, jira.Creates));
        Assert.Equal(HelpdeskFailureAction.Create, await CaptureAsync(host, null, key, now));
        Assert.Equal((1, 1), (jira.Lookups, jira.Creates));
        Assert.NotNull((await ReadAsync(host, key)).JiraId);
        await DailyAsync(host);
        Assert.Equal((2, 1), (jira.Lookups, jira.Creates));
    }

    private static WebApplicationFactory<Program> Start(ApiFactory database, HelpdeskIncidentSimulation jira) =>
        database.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(services => services.AddHelpdeskIncidentSimulation(jira));
        });

    private static async Task DailyAsync(WebApplicationFactory<Program> host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<HelpdeskDailyJob>().RunAsync(Ct);
    }

    private static async Task<HelpdeskIncident> ReadAsync(WebApplicationFactory<Program> host, string key)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<HelpdeskIncident>()
            .AsNoTracking().SingleAsync(x => x.OrganizationId == null && x.Fingerprint == key, Ct);
    }
}
