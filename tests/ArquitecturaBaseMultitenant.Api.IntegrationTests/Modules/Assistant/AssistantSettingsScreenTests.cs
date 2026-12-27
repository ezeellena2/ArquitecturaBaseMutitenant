using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

/// <summary>
/// E1a: Configuración de la organización la abre tanto quien ve su configuración como quien solo administra integraciones, y el
/// ícono del Asistente la reconoce para los dos.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class AssistantSettingsScreenTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(Permissions.Settings.Read, true)]
    [InlineData(Permissions.Integrations.Manage, true)]
    [InlineData(Permissions.Users.Read, false)]
    public async Task Settings_is_a_known_screen_for_who_can_open_it(string permission, bool expected)
    {
        using var ownerClient = AssistantTestData.Client(factory);
        var owner = await AccountJourney.RegisterAsync(factory, ownerClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Pantalla de configuración", Ct);
        using var memberClient = AssistantTestData.Client(factory);
        var account = await AccountJourney.RegisterAsync(factory, memberClient, Ct);
        var memberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, account.UserId, Ct);
        using (var setup = factory.Services.CreateScope())
        {
            var services = setup.ServiceProvider;
            services.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
            var role = Role.Create("Pantalla", null, RoleScope.Organization, null, [Permissions.Assistant.Use, permission]).Value;
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                var db = services.GetRequiredService<ApplicationDbContext>();
                db.AddRange(role, RoleAssignment.Assign(memberId, role.Id, role.Scope, null, null).Value);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }
        await AssistantTestData.EnableAsync(factory, tenantId);

        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<ICurrentUser>(new Actor(account.UserId)))));
        await using var scope = host.Services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        provider.GetRequiredService<ITenantAccessInitializer>().SetFromAccess(tenantId, TenantKind.Business);
        await AssistantExecutionActorTests.AcceptNoticeAsync(provider);
        var screen = provider.GetRequiredService<AssistantScreenCatalog>().FindByKey(Access.Business, "business.settings")!.Screen;

        Assert.Equal(expected, await provider.GetRequiredService<AssistantScreenContextPolicy>().CanOpenScreenAsync(screen, Ct));
    }

    private sealed class Actor(Guid id) : ICurrentUser
    {
        public Guid? UserId => id;
        public Access? Access => Domain.Users.Access.Business;
    }
}
