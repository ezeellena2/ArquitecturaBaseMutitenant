using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk.HelpdeskIncidentPersistenceTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Solo escribe en el registro de dos servidores. La aplicación consume y agrupa las fallas sin ayuda del test.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskFailureAutomationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Two_hosts_capture_only_trusted_isolated_failures_and_keep_the_original_scope()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        HelpdeskFailureOrigin? origin = null;
        var jira = new HelpdeskIncidentSimulation();
        await using var first = Start(database, () => origin, jira);
        await using var second = Start(database, () => origin, jira);
        using var client = Client(first);
        var tenant = await EnableAsync(first, client);
        var a = first.Services.GetRequiredService<ILogger<TimeProvider>>();
        var b = second.Services.GetRequiredService<ILogger<TimeProvider>>();
        var fault = new InvalidOperationException(Hidden);

        ExceptionLog.Write(a, Hidden, fault);
        origin = new(tenant, "/fixture/{id}");
        ExceptionLog.Write(first.Services.GetRequiredService<ILogger<HelpdeskFailureAutomationTests>>(), Hidden, fault);
        ExceptionLog.Write(a, Hidden, new InvalidOperationException(Hidden, new OperationCanceledException()));
        ExceptionLog.Write(a, Hidden, new AggregateException(fault));
        ExceptionLog.Write(a, Hidden, fault);
        ExceptionLog.Write(b, Hidden, fault);
        origin = new(null, "/fixture/{id}");
        ExceptionLog.Write(a, Hidden, fault);
        ExceptionLog.Write(b, Hidden, fault);
        origin = null;

        await jira.FirstCreation.WaitAsync(TimeSpan.FromSeconds(45), Ct);
        var rows = await WaitForBothAsync(first);
        Assert.Equal(2, rows.Length);
        var business = Assert.Single(rows, row => row.OrganizationId == tenant);
        var global = Assert.Single(rows, row => row.OrganizationId is null);
        Assert.Equal(business.Fingerprint, global.Fingerprint);
        Assert.Null(business.JiraId);
        Assert.NotNull(global.JiraId);
        Assert.True(jira.Lookups > 0);
        Assert.Equal((1, 0, 0), (jira.Creates, jira.Reopens, jira.Comments));
        Assert.All(rows, row =>
        {
            Assert.Equal(2, row.Occurrences);
            Assert.Equal(typeof(TimeProvider).FullName, row.Category);
            Assert.Equal(typeof(InvalidOperationException).FullName, row.ExceptionType);
            Assert.Equal(103, row.EventId);
        });
    }

    private static WebApplicationFactory<Program> Start(ApiFactory database, Func<HelpdeskFailureOrigin?> origin,
        HelpdeskIncidentSimulation jira) =>
        database.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(services =>
            {
                services.AddHelpdeskIncidentSimulation(jira);
                services.AddSingleton(new HelpdeskFailureSources([typeof(TimeProvider), typeof(HelpdeskFailureAutomationTests)],
                    origin, [typeof(InvalidOperationException)]));
            });
        });

    private static async Task<HelpdeskIncident[]> WaitForBothAsync(WebApplicationFactory<Program> host)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        stop.CancelAfter(TimeSpan.FromSeconds(45));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        while (true)
        {
            var rows = await db.Set<HelpdeskIncident>().AsNoTracking().Take(3).ToArrayAsync(stop.Token);
            if (rows.Length > 2 || rows.Length == 2 && rows.All(row => row.Occurrences >= 2)
                && rows.Any(row => row.OrganizationId is null && row.JiraId is not null)) return rows;
            await Task.Delay(100, stop.Token);
        }
    }
}
