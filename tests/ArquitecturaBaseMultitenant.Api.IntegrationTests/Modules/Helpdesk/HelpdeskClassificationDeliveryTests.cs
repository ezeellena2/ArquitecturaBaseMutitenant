using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Desde el formulario privado hasta el envío simulado, con permisos de Plataforma sin credenciales.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class HelpdeskClassificationDeliveryTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("62841", "allowed", 1)]
    [InlineData("62842", "denied", 0)]
    [InlineData("62843", "changed", 1)]
    [InlineData("62844", "offline", 0)]
    [InlineData("62845", "absent", 0)]
    public Task Only_a_current_suggestion_reaches_the_single_ticket(string issue, string scenario, int sends) =>
        CheckDeliveryAsync(issue, scenario, sends);

    [Theory]
    [InlineData("62846", "stale")]
    [InlineData("62847", "other type")]
    [InlineData("62848", "other ticket")]
    public Task Unrelated_choices_cannot_start_a_classification(string issue, string scenario) =>
        CheckDeliveryAsync(issue, scenario, 0);

    private async Task CheckDeliveryAsync(string issue, string scenario, int sends)
    {
        var platform = new Platform(scenario);
        var jira = new HelpdeskDeliveryTests.LocalClient(issue, $"SOP-{issue}");
        using var installed = HelpdeskTestHost.Installed(factory);
        using var target = jira.Attach(installed);
        using var host = target.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.WithoutInstalledOffers();
            services.AddSingleton<IPlatformClassificationReader>(platform);
            services.AddSingleton<IHelpdeskClassificationOptionsReader>(platform);
            services.AddScoped<IHelpdeskClassificationCatalog, HelpdeskClassificationCatalogGuard>();
            services.AddScoped<IHelpdeskClassificationSource, HelpdeskClassificationGuard>();
            services.AddScoped<HelpdeskClassificationRequester>();
            services.AddSingleton<IPlatformClassificationBudget>(platform);
            services.AddSingleton<IPlatformClassificationTransport>(platform);
            services.AddScoped<IRequestClassifier, PlatformRequestClassifier>();
        }));
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(host, client, owner, "Clasificación");
        var key = Guid.NewGuid().ToString("N");
        using var created = await HelpdeskRequestPersistenceTests.SubmitAsync(client, key, "Ejemplo privado");
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        platform.Target = new(tenant, id);
        Assert.Empty(jira.Calls);
        Assert.Equal(0, platform.Sends);

        using var replica = host.WithWebHostBuilder(_ => { });
        await DeliverAsync(host.Services, platform.Target);
        Assert.Equal(scenario is "allowed" or "denied" or "changed" ? 1 : 0, platform.Claims);
        Assert.Equal(sends, platform.Sends);
        using var replay = await HelpdeskRequestPersistenceTests.SubmitAsync(client, key, "Ejemplo privado");
        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal(id, (await replay.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
        await DeliverAsync(replica.Services, platform.Target);
        await using var finished = replica.Services.CreateAsyncScope();
        finished.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        Assert.Null(await finished.ServiceProvider.GetRequiredService<IHelpdeskClassificationSource>().ReadAsync(platform.Target, Ct));
        var stored = await finished.ServiceProvider.GetRequiredService<IHelpdeskInboxRepository>().ReadRequestAsync(id, Ct);
        Assert.Equal(issue, stored?.JiraId);
        Assert.Equal($"SOP-{issue}", stored?.JiraKey);
        Assert.Equal(["create", "find"], jira.Calls);
        Assert.Equal(platform.Target, jira.Target);
        Assert.Equal(scenario == "allowed" ? new RequestClassification("21", "43") : null, jira.Classification);
        Assert.Equal(scenario is "allowed" or "denied" or "changed" ? 1 : 0, platform.Claims);
        Assert.Equal(sends, platform.Sends);
    }

    internal static async Task DeliverAsync(IServiceProvider provider, HelpdeskTicketTarget target)
    {
        await using var scope = provider.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(target.OrganizationId, TenantKind.Business);
        var source = services.GetRequiredService<IHelpdeskClassificationSource>();
        Assert.Null(await source.ReadAsync(new(Guid.CreateVersion7(), target.RequestId), Ct));
        foreach (var step in services.GetServices<IHelpdeskSyncStep>())
            Assert.True((await step.ExecuteAsync(target.RequestId, Ct)).IsSuccess);
    }

    private sealed class Platform(string scenario) : IPlatformClassificationBudget, IPlatformClassificationTransport,
        IPlatformClassificationReader, IHelpdeskClassificationOptionsReader
    {
        private Guid authorization = Guid.CreateVersion7();
        private RequestClassificationPermit? issued;
        internal HelpdeskTicketTarget Target { get; set; }
        internal int Claims { get; private set; }
        internal int Sends { get; private set; }

        private readonly OpenRouterUsageConnection connection = new(PlatformOpenRouterConnection.SingletonId, null, 1, true);
        private readonly OpenRouterUsageActor actor = new(Guid.CreateVersion7(), Access.Platform, null, null, "test");

        public Task<PlatformClassificationRow?> FindAsync(Guid organizationId, Guid requestId, CancellationToken ct)
        {
            Assert.Equal(Target, new HelpdeskTicketTarget(organizationId, requestId));
            var limit = new Money(1m, CurrencyCode.Create("USD").Value);
            var grant = new PlatformClassificationAuthorization(organizationId, requestId, authorization, limit, limit);
            var request = new OpenRouterUsageRequest(PlatformClassificationAuthorization.Purpose, "test", OpenRouterOwner.Platform, grant);
            var binding = new OpenRouterUsageBinding(actor, request, new(null, OpenRouterOwner.Platform), connection.Id, 1, 1);
            return Task.FromResult<PlatformClassificationRow?>(new(binding));
        }

        public Task<HelpdeskClassificationOptionsRow?> ReadAsync(HelpdeskTicketTarget target, Guid authorizationId, CancellationToken ct)
        {
            Assert.Equal(Target, target);
            Assert.Equal(authorization, authorizationId);
            if (scenario == "offline") throw new TimeoutException();
            var selected = scenario == "other ticket" ? new HelpdeskTicketTarget(target.OrganizationId, Guid.CreateVersion7()) : target;
            var kind = scenario == "other type" ? HelpdeskRequestType.Improvement : HelpdeskRequestType.Problem;
            var options = new HelpdeskClassificationOptions(authorization, [new("21", "Normal")], [new("43", "General")]);
            return Task.FromResult<HelpdeskClassificationOptionsRow?>(scenario == "absent" ? null :
                new(selected, scenario == "stale" ? 1 : 2, kind, options));
        }

        public async Task<RequestClassificationPermit?> TryClaimAsync(Guid organizationId, Guid requestId, Guid authorizationId, CancellationToken ct)
        {
            Assert.Equal(Target, new HelpdeskTicketTarget(organizationId, requestId));
            Assert.Equal(authorization, authorizationId);
            Assert.Equal(1, ++Claims);
            var binding = (await FindAsync(organizationId, requestId, ct))!.Binding;
            issued = new(new(requestId, authorizationId, binding), connection, _ => Task.FromResult(scenario != "denied"));
            return issued;
        }

        public Task<bool> CanDeliverAsync(Guid organizationId, Guid requestId, Guid authorizationId,
            RequestClassificationPermit permit, CancellationToken ct)
        {
            Assert.Same(issued, permit);
            Assert.Equal(Target, new HelpdeskTicketTarget(organizationId, requestId));
            return Task.FromResult(permit.Started && permit.Attempt?.AttemptId == authorizationId);
        }

        public Task<string?> SendOnceAsync(RequestClassificationPermit permit, string instructions, string inputJson, CancellationToken ct)
        {
            Assert.Same(issued, permit);
            Assert.True(permit.Started);
            Assert.Equal(1, ++Sends);
            using var data = JsonDocument.Parse(inputJson);
            var input = data.RootElement;
            string[] fields = ["components", "detail", "priorities", "title", "type"];
            Assert.Equal(fields, input.EnumerateObject().Select(x => x.Name).Order(StringComparer.Ordinal));
            Assert.Equal("Ejemplo privado", input.GetProperty("title").GetString());
            Assert.Equal("Falla de prueba", input.GetProperty("detail").GetString());
            if (scenario == "changed") authorization = Guid.CreateVersion7();
            return Task.FromResult<string?>("""{"priorityId":"21","componentId":"43"}""");
        }
    }
}
