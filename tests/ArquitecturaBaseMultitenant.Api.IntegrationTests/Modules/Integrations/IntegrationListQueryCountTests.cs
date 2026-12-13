using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>
/// Los listados de integraciones, de la organización y de Plataforma, hacen las mismas consultas con 10 que con 100 filas
/// (<c>docs/rules/rendimiento.md</c>, punto 2). Cada credencial trae su secreto y un rol, que es lo que muestra su fila.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class IntegrationListQueryCountTests(ApiFactory factory)
{
    private const int Count = 110;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/organization/integrations")]
    [ConstantQueryRoute("GET /api/organization/integrations/companies")]
    [ConstantQueryRoute("GET /api/organization/integrations/roles")]
    [ConstantQueryRoute("GET /api/organization/integrations/{id}/feedback")]
    public async Task Organization_integration_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Integraciones " + Guid.NewGuid().ToString("N")[..8], Ct);
        var credentialId = await SeedAsync(tenantId);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);

        (string Route, string Path)[] lists =
        [
            ("GET /api/organization/integrations", "/api/organization/integrations"),
            ("GET /api/organization/integrations/companies", "/api/organization/integrations/companies"),
            ("GET /api/organization/integrations/roles", "/api/organization/integrations/roles"),
            ("GET /api/organization/integrations/{id}/feedback", $"/api/organization/integrations/{credentialId:D}/feedback"),
        ];
        foreach (var (route, path) in lists)
            await ConstantQueryCount.AssertAsync(recorder, route,
                size => ConstantQueryCount.GetPageAsync(client, path, size, Ct));
    }

    [Fact]
    [ConstantQueryRoute("GET /api/platform/tenants/{tenantId}/integrations")]
    [ConstantQueryRoute("GET /api/platform/tenants/{tenantId}/integrations/companies")]
    [ConstantQueryRoute("GET /api/platform/tenants/{tenantId}/integrations/roles")]
    public async Task Platform_integration_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var ownerClient = Client(host);
        var owner = await AccountJourney.RegisterAsync(host, ownerClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Integraciones " + Guid.NewGuid().ToString("N")[..8], Ct);
        await SeedAsync(tenantId);
        using var client = Client(host);
        var operatorAccount = await AccountJourney.RegisterAsync(host, client, Ct);
        await PlatformOperators.GrantAsync(factory.Services, operatorAccount.UserId, PlatformOperators.All, Ct);
        await AccountJourney.AuthorizeAsync(client, "platform", Ct);

        var root = $"/api/platform/tenants/{tenantId:D}/integrations";
        (string Route, string Path)[] lists =
        [
            ("GET /api/platform/tenants/{tenantId}/integrations", root),
            ("GET /api/platform/tenants/{tenantId}/integrations/companies", root + "/companies"),
            ("GET /api/platform/tenants/{tenantId}/integrations/roles", root + "/roles"),
        ];
        foreach (var (route, path) in lists)
            await ConstantQueryCount.AssertAsync(recorder, route,
                size => ConstantQueryCount.GetPageAsync(client, path, size, Ct));
    }

    private static HttpClient Client(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> host) =>
        host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    // El módulo habilitado, 110 empresas, 110 roles, 110 credenciales con su rol y 110 comentarios en la primera.
    private async Task<Guid> SeedAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var expiresAtUtc = nowUtc.AddDays(30);
        var credentialId = Guid.Empty;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            services.GetRequiredService<ITenantFeatureRepository>().Add(
                TenantFeature.Create(tenantId, IntegrationsFeature.Key, true, TenantFeatureSource.Manual, null).Value);
            services.GetRequiredService<ISecurityEventRepository>().Add(SecurityEvent.ForTenantFeatures(
                AuditActorKind.System, Guid.Empty, tenantId, "Habilitación en la prueba de consultas", nowUtc));
            for (var index = 1; index <= Count; index++)
            {
                var company = Company.Create($"Empresa {index:D3}", null, "America/Argentina/Buenos_Aires").Value;
                var role = Role.Create($"Integración {index:D3}", null, RoleScope.Organization, null, [Permissions.Users.Read]).Value;
                var prefix = Guid.NewGuid().ToString("N")[..8];
                var credential = IntegrationCredential.Create($"Acceso {index:D3}", null, prefix, "TEST", expiresAtUtc,
                    Guid.CreateVersion7(), IntegrationCredentialCreatorKind.User);
                db.AddRange(company, role, credential,
                    IntegrationCredentialSecret.Create(tenantId, credential.Id, prefix,
                        new byte[IntegrationCredentialSecret.HashLength], expiresAtUtc),
                    IntegrationCredentialRole.Assign(credential.Id, role.Id, role.Scope, role.CompanyId, role.Name, null).Value);
                if (index == 1) credentialId = credential.Id;
                db.Add(IntegrationFeedback.Create(credentialId, IntegrationFeedbackKind.Missing, "org_users_v1",
                    $"Falta el dato {index:D3}", null, nowUtc.AddMinutes(-index)));
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return credentialId;
    }
}
