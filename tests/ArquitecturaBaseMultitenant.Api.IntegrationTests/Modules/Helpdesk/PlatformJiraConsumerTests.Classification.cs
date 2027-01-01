using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Clasificación de un pedido y acreditación tardía desde otro proceso, sin consultar un proveedor real.</summary>
public sealed partial class PlatformJiraConsumerTests
{
    private static readonly OpenRouterClassificationRoute TestRoute = new("example/classifier", "example", 128);
    private static Money Cost(decimal value) => new(value, CurrencyCode.Create("USD").Value);

    [Fact]
    public async Task Only_published_capacity_is_visible_and_only_independent_evidence_settles_the_original_reservation()
    {
        await using var isolated = new ApiFactory();
        await isolated.InitializeAsync();
        using var installed = HelpdeskTestHost.Installed(isolated);
        using var admin = installed.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var actor = await HelpdeskSettingsPersistenceTests.AuthorizeAsync(installed, admin, PlatformPermissions.Settings.Manage);
        var update = new UpdateHelpdeskSettingsRequest(30, 5, 5, 90, 365, 0, "Ensayo de comprobante tardío",
            DailyClassificationBudget: Cost(2), MonthlyClassificationBudget: Cost(4));
        var json = HelpdeskSettingsPersistenceTests.BudgetJson;
        using var saved = await admin.PutAsJsonAsync("/api/platform/helpdesk/settings", update, json, Ct);
        saved.EnsureSuccessStatusCode();
        var settings = (await saved.Content.ReadFromJsonAsync<HelpdeskSettingsResponse>(json, Ct))!;
        var publication = await PublishAsync(installed.Services, actor, settings.Version);
        using var options = new OptionScene();
        using var capture = new ClassifierHandler();
        var jira = new HelpdeskDeliveryTests.LocalClient("89109", "SOP-89109");
        using var ticket = jira.Attach(installed);
        using var sender = ticket.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<IOpenRouterConnectionRepository, OpenRouterConnectionRepository>();
            services.AddScoped<IPlatformClassificationOfferReader, PlatformClassificationOfferReader>();
            services.AddScoped<IPlatformClassificationStore, PlatformClassificationStore>();
            services.AddSingleton<IHelpdeskJiraOptionsClient>(options.Client);
            services.AddSingleton<IHelpdeskJiraSelectionReader>(options.Reader);
            services.AddHelpdeskClassification();
            services.AddHelpdeskClassificationOffers(publication);
            services.AddOpenRouterClassificationTransport(TestRoute.Model, TestRoute.Provider, TestRoute.MaxTokens);
            services.Configure<HttpClientFactoryOptions>(nameof(OpenRouterClassificationTransport), configuration =>
                configuration.HttpMessageHandlerBuilderActions.Add(http =>
                {
                    http.PrimaryHandler.Dispose();
                    http.PrimaryHandler = capture;
                }));
        }));
        using var member = sender.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(sender, member, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(sender, member, owner, "Prueba de clasificación");
        var limits = await member.GetFromJsonAsync<JsonElement>("/api/organization/helpdesk/limits", Ct);
        Assert.True(limits.GetProperty("classifies").GetBoolean());
        Assert.DoesNotContain(TestRoute.Model, limits.ToString(), StringComparison.Ordinal);
        Assert.Empty(options.Paths);
        Assert.Equal(0, capture.Calls);

        using var created = await HelpdeskRequestPersistenceTests.SubmitAsync(member, Guid.NewGuid().ToString("N"), "Ensayo de alta");
        var target = new HelpdeskTicketTarget(tenant, (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
        var approved = Authorize(target, actor, settings, publication);
        await using (var seed = sender.Services.CreateAsyncScope())
        {
            await StoreEvidenceAsync(seed.ServiceProvider, db => db.Add(PlatformClassificationOffer.From(approved)));
        }

        await HelpdeskClassificationDeliveryTests.DeliverAsync(sender.Services, target);
        Assert.Equal(new RequestClassification("2", "31"), jira.Classification);
        Assert.Equal(3, options.Paths.Count);
        Assert.Equal(1, capture.Calls);
        using var replica = sender.WithWebHostBuilder(_ => { });
        await ReconcileAfterRevocationAsync(replica.Services, approved);

        using var disabled = await admin.PutAsJsonAsync("/api/platform/helpdesk/settings",
            update with { Version = settings.Version, DailyClassificationBudget = null }, json, Ct);
        disabled.EnsureSuccessStatusCode();
        var stale = await member.GetFromJsonAsync<JsonElement>("/api/organization/helpdesk/limits", Ct);
        Assert.False(stale.TryGetProperty("classifies", out var visible) && visible.GetBoolean());
        Assert.Equal(1, capture.Calls);
        Assert.Equal(3, options.Paths.Count);
    }

    private static async Task<HelpdeskClassificationPublication> PublishAsync(IServiceProvider services, Guid actor, uint version)
    {
        await using var scope = services.CreateAsyncScope();
        var protector = scope.ServiceProvider.GetRequiredService<IPayloadProtector>();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        now = now.AddTicks(-(now.Ticks % 10));
        var masked = protector.Protect("simulado", PlatformOpenRouterConnection.ProtectionScope);
        var credential = PlatformOpenRouterCredential.Create(new(masked, actor, now, now, true));
        await StoreEvidenceAsync(scope.ServiceProvider, db =>
        {
            db.Add(credential);
            db.Add(SecurityEvent.ForPlatformSettings(AuditActorKind.PlatformOperator, actor, "Probar conexión de clasificación", now));
        });
        return new(TestRoute, credential.Version, version, now.AddMinutes(-1), now.AddMinutes(10));
    }

    private static PlatformClassificationOfferRow Authorize(HelpdeskTicketTarget target, Guid user, HelpdeskSettingsResponse settings,
        HelpdeskClassificationPublication published)
    {
        var attempt = Guid.CreateVersion7();
        var operatorAccount = new OpenRouterUsageActor(user, Access.Platform, null, null, "helpdesk");
        var account = new OpenRouterUsageAccount(null, OpenRouterOwner.Platform);
        var request = new OpenRouterUsageRequest(PlatformClassificationAuthorization.Purpose, TestRoute.Model,
            OpenRouterOwner.Platform, new(target.OrganizationId, target.RequestId, attempt,
                settings.MonthlyClassificationBudget, settings.DailyClassificationBudget));
        var credential = new OpenRouterUsageConnection(PlatformOpenRouterConnection.SingletonId, null, published.ConnectionVersion, true);
        var limits = new OpenRouterUsageLimits(account, user, published.SettingsVersion, true, true);
        var binding = new OpenRouterUsageBinding(operatorAccount, request, account, credential.Id, credential.Version, limits.Version);
        var quote = new OpenRouterUsageQuote(target.RequestId, binding, Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), Cost(2), published.UntilUtc, DateOnly.FromDateTime(published.FromUtc.AddMinutes(1)));
        var terms = new OpenRouterTariffReading(attempt, quote, published.FromUtc, published.UntilUtc, true)
        { ClassificationRoute = TestRoute };
        return new(2, new(operatorAccount, request, true, true, true, credential, limits), terms, true);
    }

    private static async Task ReconcileAfterRevocationAsync(IServiceProvider services, PlatformClassificationOfferRow approved)
    {
        var quote = approved.Tariff.Quote;
        var attempt = new OpenRouterUsageAttempt(quote.OperationId, approved.Tariff.AttemptId, quote.Binding);
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var db = provider.GetRequiredService<ApplicationDbContext>();
        var tenantId = quote.Binding.Request.Classification!.OrganizationId;
        provider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        var sources = provider.GetRequiredService<IPlatformClassificationOfferReader>();
        Assert.Null(await sources.FindAsync(Guid.NewGuid(), attempt.OperationId, Ct));
        Assert.Equal(approved, await sources.FindAsync(tenantId, attempt.OperationId, Ct));
        Assert.Null(await sources.FindReceiptAsync(attempt.OperationId, attempt.AttemptId, Ct));
        var usage = provider.GetRequiredService<IOpenRouterUsageService>();
        Assert.True((await usage.ReconcileAsync(attempt, Ct)).IsFailure);
        // La conciliación sin comprobante revierte la transacción y desvincula las entidades.
        var row = await db.Set<PlatformClassificationOffer>().AsTracking().SingleAsync(Ct);
        var actual = new OpenRouterUsageReceipt(attempt, "comprobante-local", Cost(0.000123456789m));
        var proof = new OpenRouterReceiptReading(quote, actual, true, true);
        await StoreEvidenceAsync(provider, _ =>
        {
            row.Revoke();
            Assert.Throws<ArgumentException>(() => row.Confirm(proof with { Final = false }));
            Assert.Throws<ArgumentException>(() => row.Confirm(proof with { Quote = quote with { TariffId = Guid.NewGuid() } }));
            row.Confirm(proof);
        });
        Assert.Null(await sources.FindReceiptAsync(row.OperationId, Guid.NewGuid(), Ct));
        Assert.Equal(proof, (await sources.FindReceiptAsync(row.OperationId, row.AttemptId, Ct))?.Reading);
        Assert.True((await usage.ReconcileAsync(attempt, Ct)).IsSuccess);
        Assert.True((await usage.ReconcileAsync(attempt, Ct)).IsSuccess);
        var periods = await db.Set<PlatformClassificationPeriod>().AsNoTracking().ToListAsync(Ct);
        Assert.Equal(2, periods.Count);
        Assert.All(periods, period =>
        {
            Assert.Equal(0m, period.Held);
            Assert.Equal(actual.Amount.Amount, period.Spent);
        });
    }

    private static async Task StoreEvidenceAsync(IServiceProvider services, Action<ApplicationDbContext> write)
    {
        var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            write(services.GetRequiredService<ApplicationDbContext>());
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private sealed class ClassifierHandler : HttpMessageHandler
    {
        internal int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(1, ++Calls);
            Assert.Equal("simulado", request.Headers.Authorization?.Parameter);
            var message = new { role = "assistant", content = """{"priorityId":"2","componentId":"31"}""" };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    model = TestRoute.Model,
                    usage = new { cost = 18.25m },
                    choices = new[] { new { finish_reason = "stop", message } }
                }),
            });
        }
    }
}
