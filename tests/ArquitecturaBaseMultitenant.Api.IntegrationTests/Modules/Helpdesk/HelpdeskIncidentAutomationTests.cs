using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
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

    [Fact]
    public async Task The_scheduled_dispatcher_recovers_both_pages_of_previously_captured_incidents()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var jira = new HelpdeskIncidentSimulation();
        using var host = Start(database, jira);
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var seeded = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            // Capturas anteriores al arranque. Tres días con 17 altas cada uno, sin cambiar los límites.
            for (var i = 0; i < 51; i++)
            {
                var at = now.AddDays(-(i / 17));
                db.Add(HelpdeskIncident.Create(null, Guid.CreateVersion7().ToString("N"), at, at, "Synthetic", 42, null));
            }
            // Al habilitar la salida no se manda el historial.
            db.Add(HelpdeskIncident.Create(null, Guid.CreateVersion7().ToString("N"), now.AddDays(-8), now.AddDays(-8), "Synthetic", 42, null));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(seeded.IsSuccess);
        Assert.Equal(0, jira.Creates);

        // Se sustituye solo el disparo del reloj. El registro, el despacho y la conciliación son los del servidor.
        await services.GetRequiredService<ScheduledJobDispatcher>().RunAsync(HelpdeskDailyJob.Id, Ct);

        Assert.Equal(51, jira.Creates);
        Assert.Equal(51, await db.Set<HelpdeskIncident>().AsNoTracking()
            .Where(x => x.OrganizationId == null && x.JiraId != null).Select(x => x.JiraId).Distinct().CountAsync(Ct));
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
