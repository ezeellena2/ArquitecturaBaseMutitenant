using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>SP-13. La pantalla, las lecturas y la ficha contextual consultan el mismo pedido sin enviar su contenido al modelo.</summary>
public sealed partial class AssistantToolsExecutionTests
{
    [Fact]
    public async Task Helpdesk_questions_reread_the_current_members_request_without_the_description_or_captures()
    {
        var ct = AssistantTestData.Ct;
        using var installed = HelpdeskTestHost.Installed(factory);
        using var owner = installed.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(installed, owner, ct);
        var tenant = await HelpdeskRequestPersistenceTests.EnableAsync(installed, owner, account, "Consultas de pedidos");
        await AssistantTestData.EnableAsync(factory, tenant);
        const string title = "No puedo exportar la planilla";
        using var saved = await HelpdeskRequestPersistenceTests.SubmitAsync(owner, Guid.NewGuid().ToString("N"), title);
        saved.EnsureSuccessStatusCode();
        var id = (await saved.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        var actor = new Actor(account.UserId, Access.Business);
        var provider = new NoChat();
        using var host = installed.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(actor));
            services.Replace(ServiceDescriptor.Singleton<IChatClientFactory>(provider));
        }));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenant, TenantKind.Business);
        await AssistantExecutionActorTests.AcceptNoticeAsync(services);
        var catalog = services.GetRequiredService<AssistantToolCatalog>();
        var mine = await AskHelpdeskAsync(catalog, "my_helpdesk_requests", new { search = "planilla" });
        var row = Assert.Single(mine.GetProperty("items").EnumerateArray());
        Assert.Equal(id, row.GetProperty("id").GetGuid());
        var detail = await AskHelpdeskAsync(catalog, "my_helpdesk_request", new { id });
        Assert.Equal(title, detail.GetProperty("title").GetString());
        Assert.Equal(row.GetProperty("id").GetGuid(), detail.GetProperty("id").GetGuid());
        var list = await AskHelpdeskAsync(catalog, "org_helpdesk_requests", new { requestedByUserId = account.UserId });
        Assert.Equal(id, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        var limits = await AskHelpdeskAsync(catalog, "org_helpdesk_limits", new { });
        var web = await owner.GetFromJsonAsync<JsonElement>("/api/organization/helpdesk/limits", ct);
        Assert.Equal(web.GetProperty("maxCaptures").GetInt32(), limits.GetProperty("maxCaptures").GetInt32());
        Assert.True((await catalog.Find("my_helpdesk_request")!.ExecuteAsync(Args(new { id = Guid.NewGuid() }), ct)).IsFailure);
        actor.Access = Access.Consumer;
        Assert.True((await catalog.Find("my_helpdesk_request")!.ExecuteAsync(Args(new { id }), ct)).IsFailure);
        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public async Task Platform_inbox_excludes_private_search_results_and_rechecks_permission_before_each_lookup()
    {
        var ct = AssistantTestData.Ct;
        using var installed = HelpdeskTestHost.Installed(factory);
        using var owner = installed.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var account = await AccountJourney.RegisterAsync(installed, owner, ct);
        var organizationId = await HelpdeskRequestPersistenceTests.EnableAsync(installed, owner, account, "Soporte de ejemplo");
        const string title = "Archivo confidencial";
        using var saved = await HelpdeskRequestPersistenceTests.SubmitAsync(owner, Guid.NewGuid().ToString("N"), title);
        saved.EnsureSuccessStatusCode();
        var id = (await saved.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
        await using (var origin = installed.Services.CreateAsyncScope())
        {
            origin.ServiceProvider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(organizationId, TenantKind.Business);
            Assert.True((await origin.ServiceProvider.GetRequiredService<IHelpdeskInboxService>().PublishAsync(id, ct)).IsSuccess);
        }

        using var client = AssistantTestData.Client(factory);
        var user = await AccountJourney.RegisterAsync(factory, client, ct);
        await PlatformOperators.GrantAsync(factory.Services, user.UserId,
            [PlatformPermissions.Assistant.Use, PlatformPermissions.Helpdesk.Read], ct);
        using var host = installed.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(user.UserId, Access.Platform)));
            services.Replace(ServiceDescriptor.Singleton<ILegalAcceptanceService>(new MutableLegal()));
        }));
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await AssistantExecutionActorTests.AcceptNoticeAsync(services);
        var catalog = services.GetRequiredService<AssistantToolCatalog>();
        const string inbox = "platform_helpdesk_requests";
        const string summary = "platform_helpdesk_summary";
        var hidden = await AskHelpdeskAsync(catalog, inbox, new { organizationId, search = title });
        Assert.Empty(hidden.GetProperty("items").EnumerateArray());
        var visible = await AskHelpdeskAsync(catalog, inbox, new { requestId = id });
        var row = Assert.Single(visible.GetProperty("items").EnumerateArray());
        Assert.Equal(id, row.GetProperty("id").GetGuid());
        Assert.DoesNotContain(title, row.ToString());
        var counts = await AskHelpdeskAsync(catalog, summary, new { organizationId });
        Assert.Equal(1, counts.GetProperty("totalCount").GetInt32());
        Assert.DoesNotContain(title, counts.ToString());
        Assert.Null(catalog.Find("platform_helpdesk_settings"));
        await PlatformOperators.GrantAsync(factory.Services, user.UserId, [PlatformPermissions.Assistant.Use], ct);
        foreach (var key in new[] { inbox, summary })
        {
            var tool = catalog.Find(key)!;
            Assert.False(await tool.IsAvailableAsync(ct));
            Assert.True((await tool.ExecuteAsync(Args(new { organizationId }), ct)).IsFailure);
        }
    }

    private static async Task<JsonElement> AskHelpdeskAsync(AssistantToolCatalog catalog, string key, object input)
    {
        var tool = catalog.Find(key)!;
        Assert.True(await tool.IsAvailableAsync(AssistantTestData.Ct), key);
        var answer = await tool.ExecuteAsync(Args(input), AssistantTestData.Ct);
        Assert.True(answer.IsSuccess, answer.IsFailure ? answer.Error.Code : key);
        var result = Projection(answer.Value);
        Assert.DoesNotContain("Falla de prueba", result.ToString());
        Assert.DoesNotContain("\"captures\"", result.ToString(), StringComparison.OrdinalIgnoreCase);
        return result;
    }
}
