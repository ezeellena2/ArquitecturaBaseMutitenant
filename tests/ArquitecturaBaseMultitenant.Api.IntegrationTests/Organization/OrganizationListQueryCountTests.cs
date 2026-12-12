using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>
/// Los listados del núcleo de una organización hacen las mismas consultas con 10 que con 100 filas
/// (<c>docs/rules/rendimiento.md</c>, punto 2). Cada fila trae lo que la vuelve cara: personas con rol, correo y dos
/// empresas, y entradas de auditoría de personas distintas.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class OrganizationListQueryCountTests(ApiFactory factory)
{
    private const int Count = 110;
    private const string Zone = "America/Argentina/Buenos_Aires";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    [ConstantQueryRoute("GET /api/users/paged")]
    [ConstantQueryRoute("GET /api/roles/paged")]
    [ConstantQueryRoute("GET /api/companies/paged")]
    [ConstantQueryRoute("GET /api/companies/{companyId}/members/paged")]
    [ConstantQueryRoute("GET /api/organization/audit")]
    [ConstantQueryRoute("GET /api/organization/audit/actors/paged")]
    public async Task Organization_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Listados " + Guid.NewGuid().ToString("N")[..8], Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        var firstCompanyId = await SeedAsync(tenantId);

        (string Route, string Path, string SizeParameter)[] lists =
        [
            ("GET /api/users/paged", "/api/users/paged", "pageSize"),
            ("GET /api/roles/paged", "/api/roles/paged", "pageSize"),
            ("GET /api/companies/paged", "/api/companies/paged", "pageSize"),
            ("GET /api/companies/{companyId}/members/paged", $"/api/companies/{firstCompanyId:D}/members/paged", "pageSize"),
            ("GET /api/organization/audit", "/api/organization/audit?period=all", "limit"),
            ("GET /api/organization/audit/actors/paged", "/api/organization/audit/actors/paged?period=all", "pageSize"),
        ];
        foreach (var (route, path, sizeParameter) in lists)
            await ConstantQueryCount.AssertAsync(recorder, route,
                size => ConstantQueryCount.GetPageAsync(client, path, size, Ct, sizeParameter));
    }

    // Cada persona: correo principal, un rol de la organización, la primera empresa con un rol de empresa y su propia
    // empresa, y una entrada de auditoría hecha por ella. Devuelve la empresa que tiene a todas.
    private async Task<Guid> SeedAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var companies = Enumerable.Range(1, Count).Select(index => Company.Create($"Empresa {index:D3}", null, Zone).Value).ToArray();
        var companyRole = Role.Create("Equipo de empresa", null, RoleScope.AnyCompany, null, [Permissions.Company.Members.Read]).Value;
        await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(companies);
            db.Add(companyRole);
            for (var index = 0; index < Count; index++)
            {
                var role = Role.Create($"Rol {index + 1:D3}", null, RoleScope.Organization, null, [Permissions.Users.Read]).Value;
                var user = ApplicationUser.Create($"Persona {index + 1:D3}", "es-AR", Zone, nowUtc).Value;
                var method = LoginMethod.CreateEmail(user.Id, Email.Create($"persona{index + 1:D3}-{tenantId:N}@example.test").Value);
                method.Verify(nowUtc);
                Assert.True(method.MakePrimary().IsSuccess);
                user.Email = method.Value;
                var member = Member.Invite(user.Id);
                Assert.True(member.Activate(nowUtc).IsSuccess);
                db.AddRange(role, user, method, member,
                    RoleAssignment.Assign(member.Id, role.Id, RoleScope.Organization, null, null).Value,
                    CompanyMembership.Create(companies[0].Id, member.Id).Value,
                    RoleAssignment.Assign(member.Id, companyRole.Id, RoleScope.AnyCompany, null, companies[0].Id).Value,
                    AuditEntry.Create(tenantId, AuditActorKind.User, user.Id, AuditAction.Updated, nameof(Member), member.Id,
                        "{}", nowUtc.AddMinutes(-index)));
                if (index > 0) db.Add(CompanyMembership.Create(companies[index].Id, member.Id).Value);
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        return companies[0].Id;
    }
}
