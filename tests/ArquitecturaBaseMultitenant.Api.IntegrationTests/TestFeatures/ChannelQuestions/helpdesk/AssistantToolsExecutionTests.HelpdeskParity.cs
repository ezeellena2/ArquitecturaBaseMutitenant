using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using HelpdeskMcpFixture = ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations.McpTestData;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>SP-11 y SP-13. Comparar las lecturas antes de retirar Soporte durante la consulta.</summary>
public sealed partial class AssistantToolsExecutionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Helpdesk_reads_match_the_screen_and_stop_on_deactivation_after_the_query(bool throughMcp)
    {
        var ct = AssistantTestData.Ct;
        using var installed = HelpdeskTestHost.Installed(factory);
        using var owner = HelpdeskMcpFixture.Client(installed);
        var account = await AccountJourney.RegisterAsync(installed, owner, ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(installed, owner, account, "Soporte y lectura");
        await AssistantTestData.EnableAsync(factory, tenant);
        await HelpdeskMcpFixture.EnableAsync(factory, tenant);
        using var saved = await HelpdeskRequestPersistenceTests.SubmitAsync(owner, Guid.NewGuid().ToString("N"), "Falla privada al importar");
        saved.EnsureSuccessStatusCode();
        var secret = await HelpdeskMcpFixture.IssueAsync(owner, Permissions.Helpdesk.ReadAll);
        const string list = "org_helpdesk_requests";
        const string tool = list + "_v1";
        const string path = "/api/organization/helpdesk/requests";
        var web = await owner.GetFromJsonAsync<JsonElement>(path, ct);
        var disabled = false;
        async Task DisableAsync()
        {
            await using var another = installed.Services.CreateAsyncScope();
            var services = another.ServiceProvider;
            var result = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                var repo = services.GetRequiredService<ITenantFeatureRepository>();
                await repo.LockForChangeAsync(tenant, HelpdeskFeature.Key, token);
                var feature = Assert.Single(await repo.ListForUpdateAsync(tenant, HelpdeskFeature.Key, token));
                Assert.True(feature.Update(false, feature.Source, null).IsSuccess);
                repo.MarkUpdated(feature);
                services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(AuditActorKind.System,
                    Guid.Empty, tenant, "Apagado en prueba", services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            Assert.True(result.IsSuccess);
            disabled = true;
        }

        var pause = false;
        using var replica = installed.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(account.UserId, Access.Business)));
            services.Replace(ServiceDescriptor.Singleton<IChatClientFactory>(new NoChat()));
            Decorate(services);
        }));
        using var remote = installed.WithWebHostBuilder(builder => builder.ConfigureTestServices(Decorate));
        void Decorate(IServiceCollection services)
        {
            var real = services.Single(d => d.ServiceType == typeof(IHelpdeskRequestQueryService));
            services.Remove(real);
            services.AddScoped(real.ImplementationType!);
            services.AddScoped<IHelpdeskRequestQueryService>(provider => new HeldList(
                (IHelpdeskRequestQueryService)provider.GetRequiredService(real.ImplementationType!),
                () => pause && !disabled ? DisableAsync() : Task.CompletedTask));
        }

        using var client = HelpdeskMcpFixture.Client(remote);
        await using var scope = replica.Services.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        await AssistantExecutionActorTests.AcceptNoticeAsync(scope.ServiceProvider);
        var catalog = scope.ServiceProvider.GetRequiredService<AssistantToolCatalog>();
        var first = await catalog.Find(list)!.ExecuteAsync(Args(new { }), ct);
        Assert.True(first.IsSuccess);
        using var projected = JsonDocument.Parse(AssistantProviderJson.Serialize(first.Value));
        var ai = projected.RootElement.GetProperty("data");
        var mcp = (await HelpdeskMcpFixture.ReadAsync(client, secret, tool, new { })).GetProperty("value");
        var expected = Assert.Single(web.GetProperty("items").EnumerateArray());
        foreach (var page in new[] { ai, mcp })
        {
            var row = Assert.Single(page.GetProperty("items").EnumerateArray());
            foreach (var field in new[] { "id", "status", "type", "createdAtUtc" })
                Assert.Equal(expected.GetProperty(field).ToString(), row.GetProperty(field).ToString());
            Assert.Equal(web.GetProperty("totalCount").GetInt32(), page.GetProperty("totalCount").GetInt32());
        }

        pause = true;
        if (throughMcp)
        {
            var response = await HelpdeskMcpFixture.CallAsync(client, secret, tool, new { });
            Assert.True(response.GetProperty("result").GetProperty("isError").GetBoolean());
            Assert.DoesNotContain(expected.GetProperty("id").GetString()!, response.GetRawText());
        }
        else
        {
            var response = await catalog.Find(list)!.ExecuteAsync(Args(new { }), ct);
            Assert.True(response.IsFailure);
        }

        Assert.True(disabled);
        using var denied = await owner.GetAsync(path, ct);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, denied.StatusCode);
        Assert.DoesNotContain(tool, await HelpdeskMcpFixture.ToolsAsync(client, secret));
        Assert.False(await catalog.Find(list)!.IsAvailableAsync(ct));
    }

    private sealed class HeldList(IHelpdeskRequestQueryService real, Func<Task> onRead) : IHelpdeskRequestQueryService
    {
        public async Task<Result<HelpdeskChannelPage>> ListForChannelAsync(HelpdeskRequestsQuery query, bool own, CancellationToken ct)
        {
            var result = await real.ListForChannelAsync(query, own, ct);
            if (result.IsSuccess)
            {
                Assert.Single(result.Value.Page.Items);
                await onRead();
            }
            return result;
        }

        public Task<Result<HelpdeskRequestPageResponse>> ListOwnAsync(HelpdeskRequestsQuery query, CancellationToken ct) => real.ListOwnAsync(query, ct);
        public Task<Result<HelpdeskRequestPageResponse>> ListAsync(HelpdeskRequestsQuery query, CancellationToken ct) => real.ListAsync(query, ct);
        public Task<Result<HelpdeskRequestListItemResponse>> GetSummaryAsync(Guid id, CancellationToken ct) => real.GetSummaryAsync(id, ct);
        public Task<Result<HelpdeskRequestDetailResponse>> GetAsync(Guid id, CancellationToken ct) => real.GetAsync(id, ct);
        public Task<Result<HelpdeskCreatedResponse>> GetOwnReceiptAsync(Guid id, CancellationToken ct) => real.GetOwnReceiptAsync(id, ct);
    }
}
