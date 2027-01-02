using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Simula la pérdida de la confirmación de un alta y la recuperación en otra copia.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskDeliveryTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(61001, false, null, null)]
    [InlineData(61002, true, true, true)]
    [InlineData(61003, true, false, true)]
    [InlineData(61004, true, true, false)]
    [InlineData(61005, true, false, false)]
    [InlineData(61006, true, null, true)]
    [InlineData(61007, true, true, null)]
    [InlineData(61008, true, null, null)]
    public async Task Lost_acknowledgement_finds_the_original_and_the_second_copy_refreshes_without_reposting(
        int ticket, bool configured, bool? day, bool? month)
    {
        var budget = new PlatformBudget(day, month);
        var jira = new LocalClient(ticket.ToString(System.Globalization.CultureInfo.InvariantCulture), $"SOP-{ticket}");
        var notices = new HelpdeskNoticeRecorder();
        using var installed = HelpdeskTestHost.Installed(factory);
        using var recorded = notices.Attach(installed);
        using var host = jira.Attach(recorded, configured ? budget.Requester : null);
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
        Assert.Equal(0, notices.Count(id, owner.UserId));
        var next = await StepAsync(replica.Services);
        Assert.Equal(HelpdeskDeliveryState.Delivered, next.DeliveryState);
        Assert.Equal($"SOP-{ticket}", next.JiraKey);
        Assert.NotNull(next.RefreshPendingSinceUtc);
        // El número llega solo a la ficha abierta, aunque el estado en Jira siga igual.
        Assert.Equal(1, notices.Count(id, owner.UserId));
        var updated = await StepAsync(host.Services);
        Assert.Equal(HelpdeskRequestStatus.InProgress, updated.Status);
        Assert.Null(updated.RefreshPendingSinceUtc);
        await StepAsync(replica.Services);
        Assert.Equal(new[] { "create", "find", "read" }, jira.Calls);
        Assert.Equal(new HelpdeskTicketTarget(tenant, id), jira.Target);
        Assert.Equal(configured ? 1 : 0, budget.Claims);
        var allowed = configured && day == true && month == true;
        Assert.Equal(allowed ? 1 : 0, budget.Attempts);
        Assert.Equal(allowed ? new RequestClassification("21", "43") : null, jira.Classification);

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

    [Fact]
    public async Task A_ticket_created_while_the_author_deletes_the_account_keeps_its_number()
    {
        using var installed = HelpdeskTestHost.Installed(factory);
        using var host = new LocalClient().Attach(installed);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Baja en curso");
        using var started = await HelpdeskRequestPersistenceTests.SubmitAsync(client, Guid.NewGuid().ToString("N"), "Problema al guardar");
        var id = (await started.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        await using var scope = HelpdeskPermissionChange.Open(host.Services, tenant);
        var services = scope.ServiceProvider;
        var delivery = services.GetRequiredService<IHelpdeskDeliveryService>();
        var work = (await delivery.PrepareAsync(id, Ct)).Value!;
        Assert.NotNull(work.Draft);

        var deletion = new AccountDeletionContext(owner.UserId, TimeProvider.System.GetUtcNow().UtcDateTime, tenant, TenantKind.Business);
        var participant = Assert.Single(services.GetServices<IAccountDeletionParticipant>(),
            item => item.GetType().Name == "HelpdeskAccountDeletionParticipant");
        Assert.True((await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
        {
            await participant.ExecuteAsync(deletion, token);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct)).IsSuccess);

        // Jira contestó recién ahora. Un acuse repetido o de otro ticket no reemplaza al primero.
        foreach (var number in new[] { "64001", "64002" })
            Assert.True((await delivery.RecordAsync(work, new(HelpdeskTicketOutcome.Linked, number, "SOP-" + number), Ct)).IsSuccess);
        var row = (await services.GetRequiredService<IHelpdeskInboxRepository>().ReadRequestAsync(id, Ct))!;
        Assert.Equal(("64001", "SOP-64001", HelpdeskDeliveryState.Delivered), (row.JiraId, row.JiraKey, row.DeliveryState));
        Assert.Null(row.AuthorId);
        Assert.NotNull(row.RefreshPendingSinceUtc);
    }

    private sealed class PlatformBudget(bool? day, bool? month)
        : IPlatformClassificationBudget, IHelpdeskClassificationSource, IRequestClassifier
    {
        private readonly Guid authorization = Guid.CreateVersion7();
        private HelpdeskTicketTarget? target;
        internal int Claims { get; private set; }
        internal int Attempts { get; private set; }
        internal HelpdeskClassificationRequester Requester => new(this, this, TimeProvider.System, this,
            new(TimeProvider.System, NullLogger<PlatformClassificationOutageGuard>.Instance));

        public Task<HelpdeskClassificationAccess?> ReadAsync(HelpdeskTicketTarget request, CancellationToken ct)
        {
            target ??= request;
            Assert.Equal(target, request);
            return Task.FromResult<HelpdeskClassificationAccess?>(new(request, authorization, true, true,
                [new("21", "Normal")], [new("43", "General")]));
        }

        private RequestClassificationPermit? issuedPermit;

        public Task<RequestClassificationPermit?> TryClaimAsync(Guid organizationId, Guid requestId, Guid authorizationId, CancellationToken ct)
        {
            Assert.Equal(authorization, authorizationId);
            Assert.Equal(target, new HelpdeskTicketTarget(organizationId, requestId));
            Assert.Equal(1, ++Claims);
            if (day == true && month == true)
                issuedPermit = new RequestClassificationPermit(_ => Task.FromResult(true));
            return Task.FromResult(issuedPermit);
        }

        public Task<bool> CanDeliverAsync(Guid organizationId, Guid requestId, Guid authorizationId,
            RequestClassificationPermit permit, CancellationToken ct)
        {
            Assert.NotNull(issuedPermit);
            Assert.Same(issuedPermit, permit);
            Assert.Equal(1, Attempts);
            return Task.FromResult(authorizationId == authorization && target == new HelpdeskTicketTarget(organizationId, requestId));
        }

        public async Task<Result<RequestClassification>> ClassifyAsync(RequestClassificationInput input,
            Func<CancellationToken, Task<RequestClassificationPermit?>> beforeProviderAttempt, CancellationToken ct)
        {
            var permit = await beforeProviderAttempt(ct);
            if (permit is null || !await permit.TryBeginSendAsync(ct)) return ContractErrors.NotImplemented;
            Assert.Same(issuedPermit, permit);
            Assert.Equal(1, ++Attempts);
            return new RequestClassification("21", "43");
        }
    }

    internal sealed class LocalClient(string issue = "4123516", string key = "SOP-216")
        : IHelpdeskTicketClient, IHelpdeskConversationClient
    {
        public RequestClassification? Classification { get; private set; }
        public List<string> Calls { get; } = [];
        public HelpdeskTicketTarget Target { get; private set; }

        private Guid? expectedId;
        private string? expectedText;
        private Func<Task>? beforePost;
        private HelpdeskComment? accepted;
        public int Posts { get; private set; }
        internal bool Inaccessible { get; set; }

        internal WebApplicationFactory<Program> Attach(WebApplicationFactory<Program> host,
            HelpdeskClassificationRequester? requester = null) =>
            host.WithWebHostBuilder(builder => builder
                .UseSetting("Authentication:Issuer", "https://localhost")
                .ConfigureTestServices(services =>
                {
                    if (requester is not null) services.AddSingleton(requester);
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
            Assert.Equal(issue, jiraId);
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
            Assert.Equal(issue, jiraId);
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
            Classification = draft.Classification;
            Assert.EndsWith("/plataforma/soporte/" + Target.RequestId, draft.InboxUrl);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Uncertain));
        }

        public Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct)
        {
            Calls.Add("find");
            Assert.Equal(Target, target);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, issue, key));
        }

        public Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
        {
            Calls.Add("read");
            Assert.Equal(Target, target);
            Assert.Equal(issue, jiraId);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, jiraId, key,
                TimeProvider.System.GetUtcNow().UtcDateTime, HelpdeskRequestStatus.InProgress));
        }

        public Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct) =>
            throw new InvalidOperationException("Unexpected ticket sweep.");
    }
}
