using System.Net;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

public sealed partial class RouteIsolationMatrixTests
{
    private const string OrganizationIntegrations = "/api/organization/integrations";
    private const string PlatformTenantIntegrations = "/api/platform/tenants/{tenantid:guid}/integrations";
    private const string IntegrationCredentialKey = "integrations.credential";
    private const string IntegrationTenantKey = "integrations.tenant";
    private const string IntegrationReason = "Aislamiento de integraciones";

    static partial void AddIntegrationCases(Dictionary<string, RouteCase> cases)
    {
        const string credential = "{id:guid}";
        static string ForeignCredential(World world) => $"{OrganizationIntegrations}/{world.B(IntegrationCredentialKey)}";
        static string PlatformScope(World world) => PlatformIntegrationsPath(world.A(IntegrationTenantKey));
        static string ForeignPlatformCredential(World world) => $"{PlatformScope(world)}/{world.B(IntegrationCredentialKey)}";

        cases[$"GET {OrganizationIntegrations}/{credential}"] = Foreign(w => Business(ForeignCredential(w)));
        cases[$"GET {OrganizationIntegrations}/{credential}/feedback"] = Foreign(w => Business(ForeignCredential(w) + "/feedback"));
        cases[$"PUT {OrganizationIntegrations}/{credential}"] = Foreign(w => Business(ForeignCredential(w),
            new { name = IntegrationReason, roles = Array.Empty<object>(), version = 1 }));
        cases[$"POST {OrganizationIntegrations}/{credential}/rotate"] = Foreign(w => Business(ForeignCredential(w) + "/rotate",
            new { expiresInDays = 90, version = 1 }));
        cases[$"POST {OrganizationIntegrations}/{credential}/revoke"] = Foreign(w => Business(ForeignCredential(w) + "/revoke",
            new { version = 1 }));

        cases[$"GET {PlatformTenantIntegrations}"] = Shared(PlatformWide);
        cases[$"GET {PlatformTenantIntegrations}/companies"] = Shared(PlatformWide);
        cases[$"POST {PlatformTenantIntegrations}"] = Shared(PlatformWide);
        cases[$"GET {PlatformTenantIntegrations}/roles"] = Foreign(w => new(Caller.Platform,
            $"{PlatformScope(w)}/roles?companyId={w.B("company")}"));
        cases[$"POST {PlatformTenantIntegrations}/{credential}/rotate"] = Foreign(w => new(Caller.Platform,
            ForeignPlatformCredential(w) + "/rotate", new { reason = IntegrationReason, expiresInDays = 90, version = 1 }));
        cases[$"POST {PlatformTenantIntegrations}/{credential}/revoke"] = Foreign(w => new(Caller.Platform,
            ForeignPlatformCredential(w) + "/revoke", new { reason = IntegrationReason, version = 1 }));
    }

    static partial void AddIntegrationSeed(List<Func<World, Task>> seeds) => seeds.Add(SeedIntegrationsAsync);

    private static async Task SeedIntegrationsAsync(World world)
    {
        world.Own[IntegrationTenantKey] = world.OrganizationA;
        var platform = world.Client(Caller.Platform);
        foreach (var tenantId in new[] { world.OrganizationA, world.OrganizationB })
        {
            var enabled = await SendAsync(platform, "PUT", $"/api/platform/tenants/{tenantId}/features/{IntegrationsFeature.Key}",
                new { enabled = true, source = "Manual", version = 0, reason = IntegrationReason });
            Assert.Equal(HttpStatusCode.OK, enabled.Status);
        }

        var platformPath = PlatformIntegrationsPath(world.OrganizationA);
        var own = await CreatedIdAsync(platform, platformPath,
            new { name = "Integración propia", roles = Array.Empty<object>(), expiresInDays = 90, reason = IntegrationReason }, "id");
        var foreign = await CreatedIdAsync(world.ForeignClients[Caller.Business], OrganizationIntegrations,
            new { name = world.OrganizationMark, roles = new[] { new { roleId = world.B("role") } }, expiresInDays = 90 }, "id");
        world.Foreign[IntegrationCredentialKey] = foreign;

        using var scope = world.Factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        using var tenant = services.GetRequiredService<ITenantScope>().Enter(world.OrganizationB);
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var saved = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ApplicationDbContext>().Set<IntegrationFeedback>().Add(
                IntegrationFeedback.Create(foreign, IntegrationFeedbackKind.Missing, "org_users_v1", world.OrganizationMark, null, nowUtc));
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(saved.IsSuccess);

        world.OpenDoors.AddRange([
            (Caller.Business, $"{OrganizationIntegrations}/{own}"),
            (Caller.Business, $"{OrganizationIntegrations}/{own}/feedback"),
            (Caller.Platform, platformPath),
            (Caller.Platform, platformPath + "/companies"),
            (Caller.Platform, $"{platformPath}/roles?companyId={world.A("company")}"),
        ]);
        world.SeededTables.AddRange(["tenant.IntegrationCredentials", "tenant.IntegrationCredentialRoles", "tenant.IntegrationFeedback",
            "identity.IntegrationCredentialSecrets"]);
    }

    private static string PlatformIntegrationsPath(Guid tenantId) => $"/api/platform/tenants/{tenantId}/integrations";
}
