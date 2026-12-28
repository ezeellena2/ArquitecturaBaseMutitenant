using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>El número de organizaciones pendientes solo se consulta con el permiso individual del operador.</summary>
public sealed partial class AssistantDynamicAuthorizationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pending_organizations_require_the_operator_permission_to_discover_and_execute(bool granted)
    {
        using var client = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, account.UserId, granted
            ? [PlatformPermissions.Assistant.Use, PlatformPermissions.Tenants.Read]
            : [PlatformPermissions.Assistant.Use], Ct);
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(account.UserId, Access.Platform)))));
        using var scope = host.Services.CreateScope();
        var provider = scope.ServiceProvider;
        await AssistantExecutionActorTests.AcceptNoticeAsync(provider);
        var tools = await provider.GetRequiredService<AssistantToolCatalog>().ListAsync(Ct);
        const string key = "platform_organizations";
        Assert.Equal(granted, tools.Any(item => item.Key == key));
        var result = await Tool(provider, key).ExecuteAsync(
            Args(new { status = nameof(TenantStatus.PendingApproval), page = 1, pageSize = 10 }), Ct);
        Assert.Equal(granted, result.IsSuccess);
        if (!granted) return;
        var data = Assert.IsType<AssistantCapabilityProjectionToolData>(result.Value);
        var page = JsonSerializer.SerializeToElement(data.Data, JsonSerializerOptions.Web);
        Assert.True(page.GetProperty("totalCount").GetInt32() >= 0);
        Assert.All(page.GetProperty("items").EnumerateArray(), item =>
            Assert.Equal(nameof(TenantStatus.PendingApproval), item.GetProperty("status").GetString()));
    }
}
