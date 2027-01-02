using System.Net;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Http.Resilience;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Composición aislada. La respuesta del modelo no acredita un cargo en el libro de Plataforma.</summary>
public sealed class OpenRouterClassificationCompositionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.OK)]
    public async Task Only_a_final_receipt_for_the_reserved_quote_can_post_even_after_a_successful_response(HttpStatusCode status)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var wire = new Wire(status);
        var grant = bank.Add();
        await using var container = Build(bank, grant, wire, "test-model", "local", 64);
        var choice = await SubmitAsync(container, grant);
        Assert.Equal(status == HttpStatusCode.OK ? new RequestClassification("normal", "web") : null, choice);
        Assert.Equal(1, wire.Calls);
        var store = bank.Store;
        var entry = store.Stored(grant.RequestId);
        Assert.Equal(OpenRouterOwner.Platform, entry.Attempt.Binding.Account.Owner);
        Assert.Null(entry.Attempt.Binding.Account.OrganizationId);
        Assert.Equal(entry.Quote.Maximum, store.Budget.Held);
        Assert.Equal(entry.Quote.Maximum, store.Budget.Daily!.Held);
        Assert.Null(entry.Receipt);

        await using var scope = container.CreateAsyncScope();
        var usage = scope.ServiceProvider.GetRequiredService<IOpenRouterUsageService>();
        Assert.True((await usage.ReconcileAsync(entry.Attempt, Ct)).IsFailure);
        if (status != HttpStatusCode.OK) return;

        // La evidencia local es independiente del identificador y del importe del cuerpo HTTP.
        var actual = OpenRouterUsageLedgerDouble.Usd(0.0037m);
        store.Receipt = new(entry.Attempt, "comprobante-local", actual);
        store.ReadReceipt = reading => reading with { Final = false };
        Assert.True((await usage.ReconcileAsync(entry.Attempt, Ct)).IsFailure);
        store.ReadReceipt = reading => reading with { Quote = reading.Quote with { TariffId = Guid.NewGuid() } };
        Assert.True((await usage.ReconcileAsync(entry.Attempt, Ct)).IsFailure);
        Assert.Equal(entry.Quote.Maximum, store.Budget.Held);
        Assert.Null(store.Stored(grant.RequestId).Receipt);

        store.ReadReceipt = reading => reading;
        Assert.True((await usage.ReconcileAsync(entry.Attempt, Ct)).IsSuccess);
        Assert.Equal(store.Receipt, store.Stored(grant.RequestId).Receipt);
        Assert.Equal(actual, store.Budget.Spent);
        Assert.Equal(actual, store.Budget.Daily.Spent);
        Assert.Equal(0m, store.Budget.Held.Amount);
        Assert.Equal(0m, store.Budget.Daily.Held.Amount);
        Assert.Equal(1, wire.Calls);
    }

    [Theory]
    [InlineData(null, "local", 64, true)]
    [InlineData("test-model", null, 64, true)]
    [InlineData("test-model", "local", null, true)]
    [InlineData("test-model", "local", 64, false)]
    public async Task Incomplete_sources_leave_the_ticket_without_a_suggestion_or_reservation(
        string? model, string? provider, int? tokens, bool tariff)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var wire = new Wire(HttpStatusCode.OK);
        var grant = bank.Add();
        if (!tariff) bank.Store.ReadTariff = _ => null;
        await using var container = Build(bank, grant, wire, model, provider, tokens);
        Assert.Null(await SubmitAsync(container, grant));
        Assert.Equal(0, bank.Platform.Openings);
        Assert.Equal(0, bank.Store.Writes);
        Assert.Equal(0, wire.Calls);
    }

    [Theory]
    [InlineData("unauthorized")]
    [InlineData("daily")]
    [InlineData("monthly")]
    public async Task A_valid_route_cannot_replace_a_missing_or_unauthorized_budget_source(string missing)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var wire = new Wire(HttpStatusCode.OK);
        var grant = bank.Add();
        var store = bank.Store;
        if (missing == "unauthorized") store.ReadTariff = tariff => tariff with { Authorized = false };
        if (missing == "daily") store.Budget = store.Budget with { Daily = null };
        if (missing == "monthly") store.Budget = store.Budget with { Limit = OpenRouterUsageLedgerDouble.Usd(0) };

        await using var container = Build(bank, grant, wire, "test-model", "local", 64);
        Assert.Null(await SubmitAsync(container, grant));
        Assert.Equal(0, store.Writes);
        Assert.Equal(0, bank.Platform.Openings);
        Assert.Equal(0, wire.Calls);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("model")]
    [InlineData("provider")]
    [InlineData("tokens")]
    [InlineData("transport")]
    public async Task The_current_tariff_must_authorize_the_exact_transport_before_reserving(string mismatch)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var wire = new Wire(HttpStatusCode.OK);
        var grant = bank.Add();
        var model = mismatch == "transport" ? "other" : "test-model";
        await using var container = Build(bank, grant, wire, model, "local", 64);
        bank.Store.ReadTariff = reading => reading with
        {
            ClassificationRoute = mismatch switch
            {
                "missing" => null,
                "model" or "transport" => new("other", "local", 64),
                "provider" => new("test-model", "other", 64),
                _ => new("test-model", "local", 65),
            },
        };

        Assert.Null(await SubmitAsync(container, grant));
        Assert.Equal(0, bank.Store.Writes);
        Assert.Equal(0, bank.Platform.Openings);
        Assert.Equal(0, wire.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_route_change_after_claim_cannot_redirect_the_post_or_deliver_the_suggestion(bool afterPost)
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var wire = new Wire(HttpStatusCode.OK);
        var grant = bank.Add();
        await using var container = Build(bank, grant, wire, "test-model", "local", 64);
        void ChangeRoute() => bank.Store.ReadTariff = tariff => tariff with
        {
            ClassificationRoute = new("test-model", "other", 64),
        };
        if (afterPost) wire.AfterSend = ChangeRoute;
        else bank.Platform.DuringOpen = () =>
        {
            if (bank.Platform.Openings == 2) ChangeRoute();
        };

        Assert.Null(await SubmitAsync(container, grant));
        Assert.Equal(afterPost ? 1 : 0, wire.Calls);
        var entry = bank.Store.Stored(grant.RequestId);
        Assert.Equal(grant.AuthorizationId, entry.Reservation.ClaimedAttemptId);
        Assert.Null(entry.Receipt);
        Assert.Equal(entry.Quote.Maximum, bank.Store.Budget.Held);
    }

    [Fact]
    public async Task Matching_route_allows_delivery_and_its_removal_does_not_erase_a_final_charge()
    {
        using var bank = new PlatformClassificationBudgetTests.Bank();
        using var wire = new Wire(HttpStatusCode.OK);
        var grant = bank.Add();
        await using var container = Build(bank, grant, wire, "test-model", "local", 64);
        Assert.Equal(new RequestClassification("normal", "web"), await SubmitAsync(container, grant));
        var store = bank.Store;
        var entry = store.Stored(grant.RequestId);
        store.ReadTariff = _ => null;
        store.Receipt = new(entry.Attempt, "original", OpenRouterUsageLedgerDouble.Usd(0.002m));
        await using var scope = container.CreateAsyncScope();
        var usage = scope.ServiceProvider.GetRequiredService<IOpenRouterUsageService>();
        Assert.True((await usage.ReconcileAsync(entry.Attempt, Ct)).IsSuccess);
        Assert.Equal(store.Receipt, store.Stored(grant.RequestId).Receipt);
        Assert.Equal(1, wire.Calls);
    }

    private static async Task<RequestClassification?> SubmitAsync(ServiceProvider container, PlatformClassificationAuthorization grant)
    {
        await using var scope = container.CreateAsyncScope();
        var requester = scope.ServiceProvider.GetRequiredService<HelpdeskClassificationRequester>();
        var issued = new List<RequestClassification?>();
        var result = await requester.CreateAsync(new(new(grant.OrganizationId, grant.RequestId), HelpdeskRequestType.Problem,
            "Carga", "Pedido de ejemplo", "Prueba", null, null, null, null, "https://example.org"), (choice, _) =>
        {
            issued.Add(choice);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked));
        }, Ct);
        Assert.Equal(HelpdeskTicketOutcome.Linked, result.Outcome);
        return Assert.Single(issued);
    }

    private static ServiceProvider Build(PlatformClassificationBudgetTests.Bank bank, PlatformClassificationAuthorization grant,
        Wire wire, string? model, string? provider, int? tokens)
    {
        var read = bank.Store.ReadTariff;
        bank.Store.ReadTariff = tariff => read(tariff with { ClassificationRoute = new("test-model", "local", 64) });
        var services = new ServiceCollection();
        services.AddLogging();
        services.ConfigureHttpClientDefaults(client => client.AddStandardResilienceHandler());
        services.AddHelpdeskClassificationSteps();
        services.AddSingleton<TimeProvider>(bank.Store.Clock);
        services.AddSingleton<IPlatformClassificationReader>(bank);
        services.AddSingleton<IHelpdeskClassificationSource>(new Source(grant));
        services.AddSingleton<IOpenRouterUsageRepository>(bank.Store);
        services.AddSingleton<IUnitOfWork>(bank.Store);
        services.AddSingleton<IOpenRouterConnectionRepository>(bank.Platform);
        services.AddSingleton<IPayloadProtector>(bank.Platform);
        services.AddScoped<IRequestClassifier, DisabledRequestClassifier>();
        services.AddOpenRouterClassificationTransport(model, provider, tokens);
        services.ConfigureAll<HttpClientFactoryOptions>(options => options.HttpMessageHandlerBuilderActions.Add(builder =>
        {
            using var sockets = Assert.IsType<SocketsHttpHandler>(builder.PrimaryHandler);
            Assert.False(sockets.AllowAutoRedirect);
            Assert.False(sockets.UseCookies);
            Assert.DoesNotContain(builder.AdditionalHandlers, item => item is ResilienceHandler);
            builder.PrimaryHandler = wire;
        }));
        return services.BuildServiceProvider(validateScopes: true);
    }

    private sealed class Source(PlatformClassificationAuthorization grant) : IHelpdeskClassificationSource
    {
        public Task<HelpdeskClassificationAccess?> ReadAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
            Task.FromResult<HelpdeskClassificationAccess?>(target.OrganizationId == grant.OrganizationId
                && target.RequestId == grant.RequestId
                ? new(target, grant.AuthorizationId, true, true, [new("normal", "Normal")], [new("web", "Sitio")])
                : null);
    }

    private sealed class Wire(HttpStatusCode status) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public Action? AfterSend { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Assert.Equal(HttpMethod.Post, request.Method);
            var reply = new HttpResponseMessage(status);
            if (status == HttpStatusCode.TemporaryRedirect)
                reply.Headers.Location = new Uri("https://other.invalid");
            if (status == HttpStatusCode.OK)
                reply.Content = new StringContent("""
                    {"model":"test-model","id":"not-a-receipt","usage":{"cost":0.89},
                     "choices":[{"finish_reason":"stop","message":{"role":"assistant","content":"{\"priorityId\":\"normal\",\"componentId\":\"web\"}"}}]}
                    """);
            AfterSend?.Invoke();
            return Task.FromResult(reply);
        }
    }
}
