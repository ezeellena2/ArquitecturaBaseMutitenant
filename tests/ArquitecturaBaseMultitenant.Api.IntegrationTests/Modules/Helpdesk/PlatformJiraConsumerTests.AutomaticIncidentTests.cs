using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using static ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk.HelpdeskIncidentPersistenceTests;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Desde el registro de la aplicación hasta SOP simulado. El transporte pierde cada acuse después de guardar.</summary>
public sealed partial class PlatformJiraConsumerTests
{
    [Fact]
    public async Task Incidents_reach_Jira_only_when_the_installation_enables_it()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        foreach (var enabled in new[] { false, true })
        {
            await using var host = database.WithWebHostBuilder(builder =>
            {
                HelpdeskTestHost.Configure(builder, syncWorker: false);
                if (enabled) builder.UseSetting("Helpdesk:IncidentWritesEnabled", "true");
            });
            await using var scope = host.Services.CreateAsyncScope();
            Assert.Equal(enabled, scope.ServiceProvider.GetService<IHelpdeskIncidentAutomation>() is not null);
            Assert.Equal(enabled, scope.ServiceProvider.GetService<IHelpdeskIncidentSyncStep>() is not null);
            Assert.Equal(enabled, scope.ServiceProvider.GetService<IHelpdeskOrganizationIncidentClient>() is not null);
        }
    }

    [Fact]
    public async Task Automatic_incidents_recover_their_own_receipts_in_two_organizations_and_platform()
    {
        await using var database = new ApiFactory();
        await database.InitializeAsync();
        await using var accounts = HelpdeskTestHost.Installed(database);
        using var a = Client(accounts);
        using var b = Client(accounts);
        var first = await EnableAsync(accounts, a);
        var other = await HelpdeskRequestPersistenceTests.EnableAsync(accounts, b,
            await AccountJourney.RegisterAsync(accounts, b, Ct), "Otra");
        var connection = new Connection();
        var calls = 0;
        HelpdeskFailureOrigin? origin = null;
        var issues = new Dictionary<string, IncidentSop>();
        await using var host = database.WithWebHostBuilder(builder =>
        {
            HelpdeskTestHost.Configure(builder, syncWorker: false);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IJiraConnectionRepository>(connection);
                services.AddSingleton<IPayloadProtector>(connection);
                services.AddHelpdeskIncidentHttpSimulation(RouteAsync);
                services.AddSingleton(new HelpdeskFailureSources([typeof(TimeProvider)], () => origin,
                    [typeof(InvalidOperationException)]));
            });
        });
        var clock = host.Services.GetRequiredService<TimeProvider>();
        var start = clock.GetUtcNow().UtcDateTime;
        var one = issues["13"] = new(start, "13", first);
        var two = issues["14"] = new(start, "14", other);
        var global = issues["12"] = new(start);
        var logger = host.Services.GetRequiredService<ILogger<TimeProvider>>();
        void Log(Guid? tenant)
        {
            origin = new(tenant, "/fixture/{id}");
            ExceptionLog.Write(logger, Hidden, new InvalidOperationException(Hidden));
            origin = null;
        }

        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Log(first);
        var pending = Assert.Single(await WaitForDispatchAsync(db, 1));
        Assert.Null(pending.CreationStartedAtUtc);
        Assert.Equal(0, Volatile.Read(ref calls));
        connection.Row = ActiveConnection();
        Log(first);
        Log(other);
        Log(null);
        var rows = await WaitForDispatchAsync(db, 4);
        Assert.Single(rows.Select(x => x.Fingerprint).Distinct());
        Assert.Equal("12", Assert.Single(rows, x => x.OrganizationId is null).JiraId);
        CheckOrganization(first, "13", one);
        CheckOrganization(other, "14", two);
        one.Close(clock.GetUtcNow().UtcDateTime);
        Assert.Equal(JobRunOutcome.Completed, (await scope.ServiceProvider.GetRequiredService<HelpdeskDailyJob>().RunAsync(Ct)).Outcome);
        Log(first);
        Log(first);
        var after = await WaitForDispatchAsync(db, 6);
        Assert.Equal(4, Assert.Single(after, x => x.OrganizationId == first).Occurrences);
        Assert.Equal((1, 1, 1), (one.Creates, one.Reopens, one.Comments));
        Assert.Equal((1, 0, 0), (two.Creates, two.Reopens, two.Comments));
        Assert.Equal((1, 0, 0), (global.Creates, global.Reopens, global.Comments));

        void CheckOrganization(Guid tenant, string id, IncidentSop issue)
        {
            var row = Assert.Single(rows, x => x.OrganizationId == tenant);
            Assert.Equal(id, row.JiraId);
            var expected = JsonSerializer.SerializeToNode(new
            {
                project = new { key = "SOP" },
                issuetype = new { id = "1" },
                summary = HelpdeskTexts.Get("Request.SystemFailureTitle", CultureInfo.CurrentUICulture),
                labels = new[] { "cliente-prueba", $"org-{tenant:N}", $"pedido-{row.Id:N}" },
            });
            Assert.True(JsonNode.DeepEquals(expected, issue.CreatedFields));
        }

        async Task<HttpResponseMessage> RouteAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref calls);
            var path = request.RequestUri!.AbsolutePath;
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
            Assert.DoesNotContain(Hidden, body);
            if (path == "/rest/api/3/search/jql" && IncidentSop.IsDailySearch(JsonNode.Parse(body)!))
                return IncidentSop.Daily([.. issues.Values]);
            var id = path.StartsWith("/rest/api/3/issue/", StringComparison.Ordinal) ? path.Split('/')[5]
                : body.Contains($"org-{first:N}", StringComparison.Ordinal) ? "13"
                : body.Contains($"org-{other:N}", StringComparison.Ordinal) ? "14" : "12";
            return await issues[id].RespondAsync(request, ct);
        }
    }

    private static async Task<HelpdeskIncident[]> WaitForDispatchAsync(ApplicationDbContext db, int count)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        while (true)
        {
            var rows = await db.Set<HelpdeskIncident>().AsNoTracking().Take(4).ToArrayAsync(timeout.Token);
            if (rows.Sum(row => row.Occurrences) >= count
                && rows.All(row => row.AttemptId is null && (row.JiraId is not null || row.UnverifiedSinceUtc.HasValue)))
                return rows;
            await Task.Delay(100, timeout.Token);
        }
    }
}
