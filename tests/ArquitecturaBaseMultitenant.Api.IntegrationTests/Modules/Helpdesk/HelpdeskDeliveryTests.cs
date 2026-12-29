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
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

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
        using var host = installed.WithWebHostBuilder(builder => builder
            .UseSetting("Authentication:Issuer", "https://localhost")
            .ConfigureTestServices(services => services.AddSingleton<IHelpdeskTicketClient>(jira)));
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

    private sealed class LocalClient : IHelpdeskTicketClient
    {
        public List<string> Calls { get; } = [];
        public HelpdeskTicketTarget Target { get; private set; }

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
