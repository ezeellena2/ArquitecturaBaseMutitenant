using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.Extensions.Logging.Abstractions;
using static ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter.OpenRouterUsageLedgerDouble;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El permiso para sugerir puede vencer después de la toma. El cargo sigue ligado a la operación original.</summary>
public sealed class PlatformClassificationFlowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_single_ticket_keeps_only_an_authorized_suggestion_and_two_replicas_post_one_charge(bool revoke)
    {
        var ct = TestContext.Current.CancellationToken;
        using var bank = new PlatformClassificationBudgetTests.Bank();
        var grant = bank.Add();
        var store = bank.Store;
        var target = new HelpdeskTicketTarget(grant.OrganizationId, grant.RequestId);
        var draft = new HelpdeskTicketDraft(target, HelpdeskRequestType.Problem, "Error de carga", "No abre la página",
            "Ejemplo", null, null, null, null, "https://example.org");
        var channel = new Channel(target, grant.AuthorizationId, store, revoke);
        var requester = new HelpdeskClassificationRequester(channel, channel, store.Clock, bank.Replica(),
            new(store.Clock, NullLogger<PlatformClassificationOutageGuard>.Instance));
        bank.Platform.DuringOpen = () =>
        {
            Assert.Null(store.Stored(target.RequestId).Reservation.ClaimedAttemptId);
            Assert.Equal(Usd(1), store.Budget.Held);
            Assert.Equal(Usd(1), store.Budget.Daily!.Held);
        };

        var issued = new List<RequestClassification?>();
        var result = await requester.CreateAsync(draft, (choice, token) =>
        {
            token.ThrowIfCancellationRequested();
            issued.Add(choice);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked));
        }, ct);

        Assert.Equal(HelpdeskTicketOutcome.Linked, result.Outcome);
        Assert.Equal(revoke ? null : new RequestClassification("normal", "web"), Assert.Single(issued));
        Assert.Equal(1, channel.Calls);
        Assert.Equal(1, bank.Platform.Openings);
        var original = store.Stored(grant.RequestId);
        Assert.Equal(grant.AuthorizationId, original.Attempt.AttemptId);
        Assert.Equal(grant, original.Attempt.Binding.Request.Classification);
        Assert.Equal(new OpenRouterUsageAccount(null, OpenRouterOwner.Platform), original.Attempt.Binding.Account);
        Assert.Null(original.Receipt);
        Assert.Equal(2, store.Writes);

        // El comprobante llega después del alta. Las dos copias procesan exactamente la misma referencia.
        var charge = Usd(0.012345m);
        store.Receipt = new(original.Attempt, "cargo-unico", charge);
        var results = await Task.WhenAll(store.Replica().ReconcileAsync(original.Attempt, ct),
            store.Replica().ReconcileAsync(original.Attempt, ct));

        Assert.All(results, item => Assert.True(item.IsSuccess));
        Assert.Equal(original with { Receipt = store.Receipt }, store.Stored(grant.RequestId));
        Assert.Equal(3, store.Writes);
        Assert.Equal(Usd(0), store.Budget.Held);
        Assert.Equal(Usd(0), store.Budget.Daily!.Held);
        Assert.Equal(charge, store.Budget.Spent);
        Assert.Equal(charge, store.Budget.Daily.Spent);
        Assert.Equal(!revoke, await bank.Replica().CanDeliverAsync(grant.OrganizationId, grant.RequestId,
            grant.AuthorizationId, Assert.IsType<RequestClassificationPermit>(channel.Permit), ct));
        Assert.Equal(1, bank.Platform.Openings);
        Assert.Equal(1, channel.Calls);
    }

    [Fact]
    public async Task Rotation_after_sending_discards_only_the_suggestion_and_keeps_the_original_attempt()
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        var grant = bank.Add();
        var target = new HelpdeskTicketTarget(grant.OrganizationId, grant.RequestId);
        var source = new Channel(target, grant.AuthorizationId, bank.Store, revoke: false);
        var draft = new HelpdeskTicketDraft(target, HelpdeskRequestType.Problem, "Pantalla", "Falta la vista",
            "Ejemplo", null, null, null, null, "https://example.org");
        var transport = new RotatingTransport(bank, grant);
        var requester = new HelpdeskClassificationRequester(source, new PlatformRequestClassifier(transport),
            bank.Store.Clock, bank.Replica(),
            new(bank.Store.Clock, NullLogger<PlatformClassificationOutageGuard>.Instance));
        var tickets = new List<RequestClassification?>();

        var result = await requester.CreateAsync(draft, (choice, token) =>
        {
            token.ThrowIfCancellationRequested();
            tickets.Add(choice);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked));
        }, TestContext.Current.CancellationToken);

        Assert.Equal(HelpdeskTicketOutcome.Linked, result.Outcome);
        Assert.Null(Assert.Single(tickets));
        Assert.Equal(1, transport.Sends);
        Assert.Equal(1, bank.Platform.Openings);
        Assert.Equal(2, bank.Store.Writes);
        var original = bank.Store.Stored(grant.RequestId);
        Assert.Equal(grant.AuthorizationId, original.Reservation.ClaimedAttemptId);
        Assert.Equal(bank.Platform.Version - 1, original.Attempt.Binding.ConnectionVersion);
        Assert.Equal(new OpenRouterUsageAccount(null, OpenRouterOwner.Platform), original.Attempt.Binding.Account);
    }

    private sealed class RotatingTransport(PlatformClassificationBudgetTests.Bank bank,
        PlatformClassificationAuthorization grant) : IPlatformClassificationTransport
    {
        internal int Sends { get; private set; }

        public Task<string?> SendOnceAsync(RequestClassificationPermit permit, string instructions, string inputJson, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Assert.Equal(1, ++Sends);
            var row = bank.Store.Stored(grant.RequestId);
            Assert.Equal(grant.AuthorizationId, row.Reservation.ClaimedAttemptId);
            Assert.Equal(bank.Platform.Version, row.Attempt.Binding.ConnectionVersion);
            // La proyección de uso aún cree vigente la versión anterior al llegar la respuesta.
            bank.Platform.Version++;
            return Task.FromResult<string?>("""{"priorityId":"normal","componentId":"web"}""");
        }
    }

    private sealed class Channel(HelpdeskTicketTarget target, Guid authorizationId, OpenRouterUsageLedgerDouble store,
        bool revoke) : IHelpdeskClassificationSource, IRequestClassifier
    {
        public int Calls { get; private set; }
        public RequestClassificationPermit? Permit { get; private set; }

        public Task<HelpdeskClassificationAccess?> ReadAsync(HelpdeskTicketTarget current, CancellationToken ct)
        {
            Assert.Equal(target, current);
            return Task.FromResult<HelpdeskClassificationAccess?>(new(target, authorizationId, true, true,
                [new("normal", "Normal")], [new("web", "Sitio")]));
        }

        public async Task<Result<RequestClassification>> ClassifyAsync(RequestClassificationInput input,
            Func<CancellationToken, Task<RequestClassificationPermit?>> beforeProviderAttempt, CancellationToken ct)
        {
            Permit = Assert.IsType<RequestClassificationPermit>(await beforeProviderAttempt(ct));
            Assert.True(await Permit.TryBeginSendAsync(ct));
            Assert.Equal(authorizationId, store.Stored(target.RequestId).Reservation.ClaimedAttemptId);
            Calls++;
            if (revoke)
                store.Scope = store.Scope with { Connection = store.Scope.Connection! with { CanInfer = false } };
            return new RequestClassification(Assert.Single(input.Priorities).Id, Assert.Single(input.Components).Id);
        }
    }
}
