using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Reinicia el host sobre una base y un vhost propios. Solo el consumidor de la aplicación sincroniza.</summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class HelpdeskAutomaticRecoveryTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_restart_reconciles_the_lost_comment_receipt_and_daily_read_recovers_a_missed_signal()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var jira = new SimulatedJira();
        RequestKey key;
        Guid retryId;
        await using (var first = jira.Start(database, worker: true))
        {
            using var client = Client(first);
            key = await SubmitAsync(first, client);
            await WaitForRequestAsync(first, key, IsLinked);
            using var post = new HttpRequestMessage(HttpMethod.Post, $"/api/organization/helpdesk/requests/{key.Id}/replies");
            post.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
            post.Content = JsonContent.Create(new { text = "Aclaración para soporte" });
            using var reply = await client.SendAsync(post, Ct);
            Assert.Equal(HttpStatusCode.Accepted, reply.StatusCode);
            await WaitForRequestAsync(first, key, (_, message) =>
                jira.Posts == 1 && message is { DeliveryState: HelpdeskDeliveryState.Uncertain, CommentId: null });
            retryId = await PublishedHelpdeskEventAsync(database, key.Tenant, Ct, deferred: true);
        }

        jira.RevealReceipt();
        await using var restarted = jira.Start(database, worker: true);
        await WaitForRequestAsync(restarted, key, (request, message) => IsLinked(request, message)
            && message is { DeliveryState: HelpdeskDeliveryState.Delivered, CommentId: "901", FromSupport: false });
        await WaitForCompletedTurnAsync(database, key.Tenant, retryId);
        Assert.Equal(1, jira.Creates);
        Assert.Equal(1, jira.Posts);
        Assert.Equal(0, jira.Sweeps);

        // El reloj avanza solo en este host. Sustituimos el disparo de calendario, no los pasos de Soporte.
        jira.ResolveWithoutWebhook();
        await using var scope = restarted.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ScheduledJobDispatcher>().RunAsync(HelpdeskDailyJob.Id, Ct);
        Assert.Equal(1, jira.Sweeps);
        await WaitForRequestAsync(restarted, key, (request, message) =>
            request.Status == HelpdeskRequestStatus.Resolved && request.NextAttemptAtUtc is null &&
            message is { DeliveryState: HelpdeskDeliveryState.Delivered, CommentId: "901", FromSupport: false });
        Assert.Equal(1, jira.Creates);
        Assert.Equal(1, jira.Posts);
    }

    [Fact]
    public async Task Only_the_recovered_pointer_for_the_lost_publication_delivers_the_request()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var jira = new SimulatedJira();
        RequestKey key;
        Guid eventId;
        await using (var producer = jira.Start(database, worker: false))
        {
            using var client = Client(producer);
            key = await SubmitAsync(producer, client);
            eventId = await PublishedHelpdeskEventAsync(database, key.Tenant, Ct);
        }

        Assert.Equal(0, jira.Creates);
        await LoseHelpdeskPointerAsync(database, key.Tenant, eventId, Ct);
        await using var consumer = jira.Start(database, worker: true);
        await WaitForRequestAsync(consumer, key, IsLinked);
        await WaitForCompletedTurnAsync(database, key.Tenant, eventId);
        Assert.Equal(1, jira.Creates);
        Assert.Equal(0, jira.Posts);
    }

    private static bool IsLinked(HelpdeskRequest row, HelpdeskMessage? _) =>
        row is
        {
            DeliveryState: HelpdeskDeliveryState.Delivered, JiraId: "4123516",
            Status: HelpdeskRequestStatus.InProgress, NextAttemptAtUtc: null, RefreshPendingSinceUtc: null
        };

    private sealed record RequestKey(Guid Tenant, Guid Id);

    private static HttpClient Client(WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private static async Task<RequestKey> SubmitAsync(WebApplicationFactory<Program> host, HttpClient client)
    {
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Entrega automática");
        using var result = await HelpdeskRequestPersistenceTests.SubmitAsync(client, Guid.NewGuid().ToString("N"), "Consulta");
        Assert.Equal(HttpStatusCode.Accepted, result.StatusCode);
        return new(tenant, (await result.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
    }

    private static async Task WaitForRequestAsync(WebApplicationFactory<Program> host, RequestKey key,
        Func<HelpdeskRequest, HelpdeskMessage?, bool> expected)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        stop.CancelAfter(TimeSpan.FromSeconds(45));
        await using var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(key.Tenant, TenantKind.Business);
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        while (true)
        {
            var row = await db.Set<HelpdeskRequest>().AsNoTracking().SingleAsync(r => r.Id == key.Id, stop.Token);
            var message = await db.Set<HelpdeskMessage>().AsNoTracking().SingleOrDefaultAsync(r => r.RequestId == key.Id, stop.Token);
            if (expected(row, message)) return;
            await Task.Delay(100, stop.Token);
        }
    }
}
