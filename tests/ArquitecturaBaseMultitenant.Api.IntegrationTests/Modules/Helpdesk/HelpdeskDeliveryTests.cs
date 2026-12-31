using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Simula la pérdida de la confirmación de un alta y la recuperación en otra copia.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskDeliveryTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Lost_acknowledgement_finds_the_original_and_the_second_copy_refreshes_without_reposting()
    {
        var jira = new LocalClient();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = jira.Attach(installed);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Reentrega");
        using var started = await HelpdeskRequestPersistenceTests.SubmitAsync(client, Guid.NewGuid().ToString("N"), "Problema al guardar");
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var id = (await started.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        using var replica = host.WithWebHostBuilder(_ => { });
        var first = await StepAsync(host.Services);
        Assert.Equal(HelpdeskDeliveryState.Uncertain, first.DeliveryState);
        Assert.Equal(0, first.Attempts);
        var next = await StepAsync(replica.Services);
        Assert.Equal(HelpdeskDeliveryState.Delivered, next.DeliveryState);
        Assert.Equal("SOP-216", next.JiraKey);
        Assert.NotNull(next.RefreshPendingSinceUtc);
        var updated = await StepAsync(host.Services);
        Assert.Equal(HelpdeskRequestStatus.InProgress, updated.Status);
        Assert.Null(updated.RefreshPendingSinceUtc);
        await StepAsync(replica.Services);
        Assert.Equal(new[] { "create", "find", "read" }, jira.Calls);
        Assert.Equal(new HelpdeskTicketTarget(tenant, id), jira.Target);

        async Task<HelpdeskRequest> StepAsync(IServiceProvider provider)
        {
            await using var scope = provider.CreateAsyncScope();
            var services = scope.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
            foreach (var step in services.GetServices<IHelpdeskSyncStep>())
                Assert.True((await step.ExecuteAsync(id, Ct)).IsSuccess);
            return Assert.IsType<HelpdeskRequest>(await services.GetRequiredService<IHelpdeskInboxRepository>()
                .ReadRequestAsync(id, Ct));
        }
    }

    internal sealed class LocalClient : IHelpdeskTicketClient, IHelpdeskConversationClient
    {
        public List<string> Calls { get; } = [];
        public HelpdeskTicketTarget Target { get; private set; }

        private Guid? expectedId;
        private string? expectedText;
        private Func<Task>? beforePost;
        private HelpdeskComment? accepted;
        public int Posts { get; private set; }
        internal bool Inaccessible { get; set; }

        internal WebApplicationFactory<Program> Attach(WebApplicationFactory<Program> host) =>
            host.WithWebHostBuilder(builder => builder
                .UseSetting("Authentication:Issuer", "https://localhost")
                .ConfigureTestServices(services =>
                {
                    services.RemoveAll<IHelpdeskTicketClient>();
                    services.RemoveAll<IHelpdeskConversationClient>();
                    services.AddSingleton<IHelpdeskTicketClient>(this);
                    services.AddSingleton<IHelpdeskConversationClient>(this);
                }));

        private bool expectJoin;

        internal void ExpectReply(Guid tenant, Guid request, Guid message, string text, Func<Task> check, bool join = false)
        {
            expectJoin = join;
            Target = new HelpdeskTicketTarget(tenant, request);
            expectedId = message;
            expectedText = text;
            beforePost = check;
        }

        public Task<HelpdeskConversationResult> ReadConversationAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
        {
            Assert.Equal(Target, target);
            Assert.Equal("4123516", jiraId);
            if (Inaccessible) return Task.FromResult(new HelpdeskConversationResult(HelpdeskTicketOutcome.Inaccessible, [], [], false));
            return Task.FromResult(new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked,
                accepted is null ? [] : Receipts(accepted), [], true));
        }

        // Una marca de respuesta ordinaria con el mismo id no confirma una adhesión ni la vuelve ambigua.
        private static HelpdeskComment[] Receipts(HelpdeskComment receipt) =>
            receipt.JoinReceipt ? [receipt with { Id = "900", JoinReceipt = false }, receipt] : [receipt];

        public Task<HelpdeskTicketResult> JoinCommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text, CancellationToken ct) =>
            PostAsync(target, jiraId, messageId, text, true, ct);

        public Task<HelpdeskTicketResult> CommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text, CancellationToken ct) =>
            PostAsync(target, jiraId, messageId, text, false, ct);

        private async Task<HelpdeskTicketResult> PostAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId,
            string text, bool join, CancellationToken ct)
        {
            Assert.Equal(expectJoin, join);
            Assert.Equal(Target, target);
            Assert.Equal("4123516", jiraId);
            Assert.Equal(expectedId, messageId);
            Assert.Equal(expectedText, text);
            Assert.Equal(1, ++Posts);
            Assert.NotNull(beforePost);
            await beforePost();
            var now = TimeProvider.System.GetUtcNow().UtcDateTime;
            accepted = new HelpdeskComment("901", null, now, now, messageId) { JoinReceipt = join };
            return new HelpdeskTicketResult(HelpdeskTicketOutcome.Uncertain);
        }

        public Task<HelpdeskTicketResult> ReopenAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId,
            CancellationToken ct) => throw new InvalidOperationException("Unexpected reopening.");

        public Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct)
        {
            Calls.Add("create");
            Target = draft.Target;
            Assert.EndsWith("/plataforma/soporte/" + Target.RequestId, draft.InboxUrl);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Uncertain));
        }

        public Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct)
        {
            Calls.Add("find");
            Assert.Equal(Target, target);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, "4123516", "SOP-216"));
        }

        public Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
        {
            Calls.Add("read");
            Assert.Equal(Target, target);
            Assert.Equal("4123516", jiraId);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, jiraId, "SOP-216",
                TimeProvider.System.GetUtcNow().UtcDateTime, HelpdeskRequestStatus.InProgress));
        }

        public Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct) =>
            throw new InvalidOperationException("Unexpected ticket sweep.");
    }
}
