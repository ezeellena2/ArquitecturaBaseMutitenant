using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>El pedido se recibe una vez aun sin saldo en uno o ambos períodos. El único transporte es local.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskPlatformBudgetTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Route = "/api/platform/helpdesk/settings";
    private static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);

    [Fact]
    public async Task Missing_or_insufficient_period_never_prevents_receipt_or_restarts_the_attempt()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var host = HelpdeskTestHost.Installed(isolated);
        using var admin = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var actor = await HelpdeskSettingsPersistenceTests.AuthorizeAsync(host, admin, PlatformPermissions.Settings.Manage);
        using var member = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, member, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, member, owner, "Topes de clasificación");
        var version = 0u;
        var window = Guid.CreateVersion7();
        foreach (var (daily, monthly, issue) in new (int? Daily, int? Monthly, string Issue)[]
        {
            (null, null, "82001"), (null, 5, "82002"), (1, 5, "82003"), (5, 1, "82004"),
            (1, 1, "82005"), (0, 5, "82006"), (5, 0, "82007"), (5, 5, "82008"),
        })
        {
            var limits = new UpdateHelpdeskSettingsRequest(30, 5, 5, 90, 365, version, "Probar topes de clasificación",
                DailyClassificationBudget: daily is { } day ? Usd(day) : null,
                MonthlyClassificationBudget: monthly is { } month ? Usd(month) : null);
            using var edited = await admin.PutAsJsonAsync(Route, limits, HelpdeskSettingsPersistenceTests.BudgetJson, Ct);
            edited.EnsureSuccessStatusCode();
            var settings = (await edited.Content.ReadFromJsonAsync<HelpdeskSettingsResponse>(HelpdeskSettingsPersistenceTests.BudgetJson, Ct))!;
            version = settings.Version;
            var key = Guid.NewGuid().ToString("N");
            using var created = await HelpdeskRequestPersistenceTests.SubmitAsync(member, key, "Prueba de topes");
            Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
            var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
            var target = new HelpdeskTicketTarget(tenant, id);
            var local = new Local(target, settings, actor, window, host.Services);
            var jira = new HelpdeskDeliveryTests.LocalClient(issue, $"SOP-{issue}");
            using var attached = jira.Attach(host);
            using var sender = attached.WithWebHostBuilder(b => b.ConfigureTestServices(local.Install));
            using var replica = sender.WithWebHostBuilder(_ => { });
            await HelpdeskClassificationDeliveryTests.DeliverAsync(sender.Services, target);
            using var replay = await HelpdeskRequestPersistenceTests.SubmitAsync(member, key, "Prueba de topes");
            Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
            await HelpdeskClassificationDeliveryTests.DeliverAsync(replica.Services, target);
            Assert.Equal(["create", "find"], jira.Calls);
            Assert.Equal(daily == 5 && monthly == 5 ? 1 : 0, local.Sends);
            await VerifyBillingAsync(replica.Services, actor, id, local.Sends);
            Assert.Equal(local.Sends == 0 ? null : new RequestClassification("21", "43"), jira.Classification);
        }
    }

    private static async Task VerifyBillingAsync(IServiceProvider services, Guid actorId, Guid id, int sends)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var entry = await db.Set<PlatformClassificationOperation>().AsNoTracking().SingleOrDefaultAsync(Ct);
        var periods = await db.Set<PlatformClassificationPeriod>().AsNoTracking().ToListAsync(Ct);
        if (sends == 0)
        {
            Assert.Null(entry);
            Assert.Empty(periods);
            return;
        }

        Assert.NotNull(entry);
        Assert.Equal(id, entry.OperationId);
        Assert.Equal(actorId, entry.ActorId);
        Assert.True(entry.Claimed);
        Assert.Null(entry.Restore().Attempt.Binding.Account.OrganizationId);
        Assert.Equal(OpenRouterOwner.Platform, entry.Restore().Attempt.Binding.Account.Owner);
        Assert.Equal(2, periods.Count);
        Assert.All(periods, row => Assert.Equal(2m, row.Held));
    }

    private sealed class Local : IHelpdeskClassificationOfferReader, IPlatformClassificationTransport, IOpenRouterConnectionRepository
    {
        private readonly HelpdeskClassificationOfferRow offer;
        private readonly PlatformOpenRouterConnection connection;
        public int Sends { get; private set; }

        public Local(HelpdeskTicketTarget target, HelpdeskSettingsResponse settings, Guid actorId,
            Guid window, IServiceProvider services)
        {
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var key = services.GetRequiredService<IPayloadProtector>().Protect("simulacion", PlatformOpenRouterConnection.ProtectionScope);
            connection = new(key, actorId, now, now, true);
            var authorization = Guid.CreateVersion7();
            var actor = new OpenRouterUsageActor(actorId, Access.Platform, null, null, "test");
            var account = new OpenRouterUsageAccount(null, OpenRouterOwner.Platform);
            var grant = new PlatformClassificationAuthorization(target.OrganizationId, target.RequestId, authorization,
                settings.MonthlyClassificationBudget, settings.DailyClassificationBudget);
            var request = new OpenRouterUsageRequest(PlatformClassificationAuthorization.Purpose, "local", OpenRouterOwner.Platform, grant);
            var link = new OpenRouterUsageConnection(PlatformOpenRouterConnection.SingletonId, null, 1, true);
            var current = new OpenRouterUsageScope(actor, request, true, true, true, link,
                new(account, actorId, settings.Version, true, true));
            var binding = new OpenRouterUsageBinding(actor, request, account, link.Id, 1, settings.Version);
            var quote = new OpenRouterUsageQuote(target.RequestId, binding, Guid.CreateVersion7(), Guid.CreateVersion7(),
                window, Usd(2), now.AddMinutes(5).AddTicks(-(now.Ticks % 10)), DateOnly.FromDateTime(now));
            var options = new HelpdeskClassificationOptions(authorization, [new("21", "Normal")], [new("43", "General")]);
            offer = new(new(target, 2, HelpdeskRequestType.Problem, options), current,
                new(authorization, quote, now.AddMinutes(-1), now.AddMinutes(10), true), false);
        }

        public void Install(IServiceCollection services)
        {
            services.WithoutInstalledOffers();
            services.AddSingleton<IHelpdeskClassificationOfferReader>(this);
            services.AddSingleton<IPlatformClassificationTransport>(this);
            services.AddSingleton<IOpenRouterConnectionRepository>(this);
            services.AddScoped<IPlatformClassificationStore, PlatformClassificationStore>();
            services.AddHelpdeskClassificationSteps();
            services.AddScoped<IRequestClassifier, PlatformRequestClassifier>();
        }

        public Task<HelpdeskClassificationOfferRow?> FindAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
            Task.FromResult<HelpdeskClassificationOfferRow?>(target == offer.Selection.Target ? offer : null);
        public Task<HelpdeskClassificationReceiptRow?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct) =>
            Task.FromResult<HelpdeskClassificationReceiptRow?>(null);
        public Task<(uint Version, PlatformOpenRouterConnection? Connection)> ReadAsync(CancellationToken ct) =>
            Task.FromResult<(uint, PlatformOpenRouterConnection?)>((1, connection));
        public Task<(uint Version, PlatformOpenRouterConnection? Connection)> LockAsync(CancellationToken ct) => throw new NotSupportedException();
        public void Set(PlatformOpenRouterConnection value) => throw new NotSupportedException();

        public Task<string?> SendOnceAsync(RequestClassificationPermit permit, string instructions, string inputJson, CancellationToken ct)
        {
            Assert.Equal(1, ++Sends);
            Assert.DoesNotContain(offer.Selection.Target.OrganizationId.ToString(), inputJson);
            Assert.DoesNotContain(offer.Selection.Target.RequestId.ToString(), inputJson);
            return Task.FromResult<string?>("""{"priorityId":"21","componentId":"43"}""");
        }
    }
}
