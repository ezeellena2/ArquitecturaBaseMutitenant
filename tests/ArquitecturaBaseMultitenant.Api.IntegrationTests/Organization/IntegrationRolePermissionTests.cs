using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

[Collection(ApiTestGroup.Name)]
public sealed partial class IntegrationRolePermissionTests(ApiFactory factory)
{
    private const string Organization = "/api/organization/integrations";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private ApiFactory Fixture { get; } = factory;

    [Fact]
    public async Task A_role_keeps_its_scope_and_cannot_be_deleted_while_a_credential_can_use_it()
    {
        using var owner = CreateClient();
        var tenantId = await StartOrganizationAsync(owner, "Roles usados por integraciones");
        await EnableAsync(tenantId);
        var north = await OrganizationJourney.CreateCompanyAsync(owner, "Norte", Ct);
        var south = await OrganizationJourney.CreateCompanyAsync(owner, "Sur", Ct);
        const string name = "Lectura del ERP";
        string[] permissions = [Permissions.Company.Members.Read];
        var roleId = await CreateRoleAsync(owner, name, RoleScope.SpecificCompany, permissions, north);
        var rolePath = $"/api/roles/{roleId:D}";
        var version = (await owner.GetFromJsonAsync<JsonElement>(rolePath, Ct)).GetProperty("version").GetUInt32();
        using var created = await AccountJourney.PostAsync(owner, Organization,
            new { name = "ERP", expiresInDays = 90, roles = new[] { new { roleId, companyId = north } } }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var credential = await created.Content.ReadFromJsonAsync<JsonElement>(Ct);

        var move = new { name, scope = nameof(RoleScope.SpecificCompany), companyId = south, permissions, version };
        using var moved = await owner.PutAsJsonAsync(rolePath, move, Ct);
        await HasCodeAsync(moved, HttpStatusCode.Conflict, RoleErrors.HasModuleAssignmentsCode);
        using var deletion = new HttpRequestMessage(HttpMethod.Delete, rolePath) { Content = JsonContent.Create(new { version }) };
        using var deleted = await owner.SendAsync(deletion, Ct);
        await HasCodeAsync(deleted, HttpStatusCode.Conflict, RoleErrors.HasModuleAssignmentsCode);

        using var revoked = await AccountJourney.PostAsync(owner, $"{Organization}/{credential.GetProperty("id").GetGuid():D}/revoke",
            new { version = credential.GetProperty("version").GetUInt32() }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, revoked.StatusCode);
        using var allowed = await owner.PutAsJsonAsync(rolePath, move, Ct);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var updatedVersion = (await allowed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("version").GetUInt32();
        using var permittedDeletion = new HttpRequestMessage(HttpMethod.Delete, rolePath)
        {
            Content = JsonContent.Create(new { version = updatedVersion }),
        };
        using var removed = await owner.SendAsync(permittedDeletion, Ct);
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, RoleScope scope, string[] permissions,
        Guid? companyId = null)
    {
        using var created = await AccountJourney.PostAsync(client, "/api/roles", new { name, scope = scope.ToString(), companyId, permissions }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await created.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private async Task<Guid> StartOrganizationAsync(HttpClient client, string name)
    {
        var owner = await AccountJourney.RegisterAsync(Fixture, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(Fixture, owner, name, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        return tenantId;
    }

    private HttpClient CreateClient() =>
        Fixture.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private async Task EnableAsync(Guid tenantId)
    {
        await using var scope = Fixture.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "Habilitación en la prueba de integraciones",
                services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
    }

    private static async Task HasCodeAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(Ct);
        Assert.Equal(code, problem!.RootElement.GetProperty("code").GetString());
    }
}
