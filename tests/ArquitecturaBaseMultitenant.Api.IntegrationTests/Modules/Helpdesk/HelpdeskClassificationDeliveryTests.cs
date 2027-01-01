using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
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
    public async Task Only_a_current_suggestion_reaches_the_single_ticket(string issue, string scenario, int sends)
    {
        var platform = new Platform(scenario);
        var jira = new HelpdeskDeliveryTests.LocalClient(issue, $"SOP-{issue}");
        using var installed = HelpdeskTestHost.Installed(factory);
        using var target = jira.Attach(installed);
        using var host = target.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IHelpdeskClassificationCatalog>(platform);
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
        Assert.Equal(scenario is "offline" or "absent" ? 0 : 1, platform.Claims);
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
        Assert.Equal(scenario is "offline" or "absent" ? 0 : 1, platform.Claims);
        Assert.Equal(sends, platform.Sends);
    }

    private static async Task DeliverAsync(IServiceProvider provider, HelpdeskTicketTarget target)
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
        IHelpdeskClassificationCatalog
    {
        private Guid authorization = Guid.CreateVersion7();
        private RequestClassificationPermit? issued;
        internal HelpdeskTicketTarget Target { get; set; }
        internal int Claims { get; private set; }
        internal int Sends { get; private set; }

        public Task<HelpdeskClassificationOptions?> FindAsync(HelpdeskTicketTarget target, int revision, HelpdeskRequestType type,
            CancellationToken ct)
        {
            Assert.Equal(Target, target);
            Assert.True(revision > 1);
            Assert.Equal(HelpdeskRequestType.Problem, type);
            if (scenario == "offline") throw new TimeoutException();
            return Task.FromResult<HelpdeskClassificationOptions?>(scenario == "absent" ? null :
                new(authorization, [new("21", "Normal")], [new("43", "General")]));
        }

        public Task<RequestClassificationPermit?> TryClaimAsync(Guid organizationId, Guid requestId, Guid authorizationId, CancellationToken ct)
        {
            Assert.Equal(Target, new HelpdeskTicketTarget(organizationId, requestId));
            Assert.Equal(authorization, authorizationId);
            Assert.Equal(1, ++Claims);
            var limit = new Money(1m, CurrencyCode.Create("USD").Value);
            var grant = new PlatformClassificationAuthorization(organizationId, requestId, authorizationId, limit, limit);
            var request = new OpenRouterUsageRequest(PlatformClassificationAuthorization.Purpose, "test", OpenRouterOwner.Platform, grant);
            var connection = new OpenRouterUsageConnection(PlatformOpenRouterConnection.SingletonId, null, 1, true);
            var actor = new OpenRouterUsageActor(Guid.CreateVersion7(), Access.Platform, null, null, "test");
            var binding = new OpenRouterUsageBinding(actor, request, new(null, OpenRouterOwner.Platform), connection.Id, 1, 1);
            issued = new(new(requestId, authorizationId, binding), connection, _ => Task.FromResult(scenario != "denied"));
            return Task.FromResult<RequestClassificationPermit?>(issued);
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
