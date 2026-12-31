using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

public sealed partial class HelpdeskAutomaticRecoveryTests
{
    private const string WebhookSecret = "helpdesk-webhook-local-fixture";

    [Fact]
    public async Task Signed_webhook_refreshes_only_the_linked_organization_once_without_a_manual_turn()
    {
        await using var database = new ApiFactory { BackgroundJobs = false };
        await database.InitializeAsync();
        var jira = new SimulatedJira();
        var observer = new WebhookReadObserver(jira);
        await using var installed = jira.Start(database, worker: true);
        await using var host = installed.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Helpdesk:Jira:WebhookSecret", WebhookSecret);
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IHelpdeskTicketClient>();
                services.AddSingleton<IHelpdeskTicketClient>(observer);
            });
        });
        using var author = Client(host);
        using var other = Client(host);
        using var sender = Client(host);
        var key = await SubmitAsync(host, author);
        await WaitForRequestAsync(host, key, IsLinked);
        var initial = await PublishedStatusAsync(host, key, HelpdeskRequestStatus.InProgress);
        var account = await AccountJourney.RegisterAsync(host, other, Ct);
        var foreign = await HelpdeskRequestPersistenceTests.EnableAsync(host, other, account, "Otra organización");
        Assert.NotEqual(key.Tenant, foreign);

        var timestamp = jira.GetUtcNow().ToUnixTimeMilliseconds();
        Assert.True(DateTimeOffset.FromUnixTimeMilliseconds(timestamp).UtcDateTime > initial.JiraUpdatedAtUtc);
        var target = new HelpdeskTicketTarget(key.Tenant, key.Id);
        var notice = Signal(target);
        observer.Arm();
        try
        {
            // El aviso firmado de otra organización no puede despertar el pedido privado.
            await SendNoticeAsync(sender, Signal(new(foreign, key.Id)));
            var unchanged = await WebhookRequestAsync(host, key);
            Assert.Equal(initial.Revision, unchanged.Revision);
            Assert.Null(unchanged.RefreshPendingSinceUtc);
            Assert.Equal(0, observer.Reads);

            await SendNoticeAsync(sender, notice);
            Assert.Equal(target, await observer.Started.Task.WaitAsync(TimeSpan.FromSeconds(45), Ct));
            await SendNoticeAsync(sender, notice);
            var pending = await WebhookRequestAsync(host, key);
            Assert.Equal(HelpdeskRequestStatus.InProgress, pending.Status);
            Assert.NotNull(pending.RefreshPendingSinceUtc);
            Assert.Equal(initial.Revision + 1, pending.Revision);
        }
        finally
        {
            observer.Release.TrySetResult();
        }

        var published = await PublishedStatusAsync(host, key, HelpdeskRequestStatus.Resolved);
        // La bandeja se publica antes de liberar el turno. Repetir también después de ese cierre.
        await WaitForRequestAsync(host, key, (row, _) => row.Status == HelpdeskRequestStatus.Resolved
            && row.RefreshPendingSinceUtc is null && row.NextAttemptAtUtc is null);
        await SendNoticeAsync(sender, notice);
        var updated = await WebhookRequestAsync(host, key);
        Assert.Equal(HelpdeskRequestStatus.Resolved, updated.Status);
        Assert.Equal(published.Revision, updated.Revision);
        Assert.Null(updated.RefreshPendingSinceUtc);
        Assert.Null(updated.NextAttemptAtUtc);
        Assert.Equal(1, observer.Reads);
        Assert.Equal(1, jira.Creates);
        Assert.Equal(0, jira.Posts);
        Assert.Equal(0, jira.Sweeps);

        var path = $"/api/organization/helpdesk/requests/{key.Id}";
        var detail = await author.GetFromJsonAsync<JsonElement>(path, Ct);
        Assert.Equal("Resolved", detail.GetProperty("request").GetProperty("status").GetString());
        using var denied = await other.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);

        byte[] Signal(HelpdeskTicketTarget destination) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            webhookEvent = "jira:issue_updated",
            timestamp,
            issue = new
            {
                id = initial.JiraId,
                key = initial.JiraKey,
                self = "https://soporte.example.test/rest/api/3/issue/" + initial.JiraId,
                fields = new
                {
                    project = new { key = "SOP" },
                    labels = new[] { "cliente-prueba", destination.OrganizationLabel, destination.RequestLabel },
                    status = new { name = "Deleted" },
                },
            },
        });
    }

    private static async Task SendNoticeAsync(HttpClient sender, byte[] body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/helpdesk/jira") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        var digest = HMACSHA256.HashData(Encoding.UTF8.GetBytes(WebhookSecret), body);
        request.Headers.Add("X-Hub-Signature", "sha256=" + Convert.ToHexStringLower(digest));
        using var response = await sender.SendAsync(request, Ct);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    private static async Task<HelpdeskRequest> WebhookRequestAsync(WebApplicationFactory<Program> host, RequestKey key)
    {
        await using var scope = host.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(key.Tenant, TenantKind.Business);
        return await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<HelpdeskRequest>()
            .AsNoTracking().SingleAsync(row => row.Id == key.Id, Ct);
    }

    private static async Task<HelpdeskTicket> PublishedStatusAsync(WebApplicationFactory<Program> host, RequestKey key,
        HelpdeskRequestStatus status)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        stop.CancelAfter(TimeSpan.FromSeconds(45));
        await using var scope = host.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        while (true)
        {
            var ticket = await db.Set<HelpdeskTicket>().AsNoTracking()
                .SingleOrDefaultAsync(t => t.OrganizationId == key.Tenant && t.Id == key.Id, stop.Token);
            if (ticket?.Status == status) return ticket;
            await Task.Delay(100, stop.Token);
        }
    }

    // Solo detiene la respuesta a la lectura. El productor, la cola y el consumidor son los del servidor.
    private sealed class WebhookReadObserver(SimulatedJira jira) : IHelpdeskTicketClient
    {
        private volatile bool armed;
        private int reads;
        internal int Reads => Volatile.Read(ref reads);
        internal TaskCompletionSource<HelpdeskTicketTarget> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal void Arm() => armed = true;

        public async Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
        {
            if (!armed) return await jira.ReadAsync(target, jiraId, ct);
            Interlocked.Increment(ref reads);
            Started.TrySetResult(target);
            await Release.Task.WaitAsync(ct);
            var current = await jira.ReadAsync(target, jiraId, ct);
            return current with { Status = HelpdeskRequestStatus.Resolved };
        }

        public Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct) =>
            jira.CreateAsync(draft, ct);

        public Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
            jira.FindAsync(target, ct);

        public Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct) =>
            jira.ChangesAsync(nextPageToken, ct);
    }
}
