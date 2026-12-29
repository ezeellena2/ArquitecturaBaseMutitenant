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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>
/// Los listados del núcleo de una organización hacen las mismas consultas con 10 que con 100 filas
/// (<c>docs/rules/rendimiento.md</c>, punto 2). Cada fila trae lo que la vuelve cara: personas con rol, correo y dos
/// empresas, roles de empresa asignados, dominios de correo y entradas de auditoría de personas distintas.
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
    [ConstantQueryRoute("GET /api/companies/{companyId}/candidates/paged")]
    [ConstantQueryRoute("GET /api/companies/{companyId}/roles/paged")]
    [ConstantQueryRoute("GET /api/organization/settings/domains/paged")]
    public async Task Organization_lists_make_the_same_queries_for_ten_or_one_hundred_rows()
    {
        var recorder = new RequestSqlRecorder();
        await using var host = recorder.Attach(factory);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Listados " + Guid.NewGuid().ToString("N")[..8], Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);
        // La primera empresa tiene a todas las personas; la segunda, a una sola, y el resto son sus candidatos.
        var (firstCompanyId, secondCompanyId) = await SeedAsync(tenantId);

        (string Route, string Path, string SizeParameter)[] lists =
        [
            ("GET /api/users/paged", "/api/users/paged", "pageSize"),
            ("GET /api/roles/paged", "/api/roles/paged", "pageSize"),
            ("GET /api/companies/paged", "/api/companies/paged", "pageSize"),
            ("GET /api/companies/{companyId}/members/paged", $"/api/companies/{firstCompanyId:D}/members/paged", "pageSize"),
            ("GET /api/organization/audit", "/api/organization/audit?period=all", "limit"),
            ("GET /api/organization/audit/actors/paged", "/api/organization/audit/actors/paged?period=all", "pageSize"),
            ("GET /api/companies/{companyId}/candidates/paged", $"/api/companies/{secondCompanyId:D}/candidates/paged", "pageSize"),
            ("GET /api/companies/{companyId}/roles/paged", $"/api/companies/{firstCompanyId:D}/roles/paged", "pageSize"),
            ("GET /api/organization/settings/domains/paged", "/api/organization/settings/domains/paged", "pageSize"),
        ];
        foreach (var (route, path, sizeParameter) in lists)
            await ConstantQueryCount.AssertAsync(recorder, route,
                size => ConstantQueryCount.GetPageAsync(client, path, size, Ct, sizeParameter));
    }

    // Cada persona: correo principal, un rol de la organización, la primera empresa con su rol de empresa y su propia
    // empresa, y una entrada de auditoría hecha por ella. Además, un dominio de correo por persona.
    private async Task<(Guid First, Guid Second)> SeedAsync(Guid tenantId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenantId);
        var db = services.GetRequiredService<ApplicationDbContext>();
        var nowUtc = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
        var companies = Enumerable.Range(1, Count).Select(index => Company.Create($"Empresa {index:D3}", null, Zone).Value).ToArray();
        var actors = new List<(Guid UserId, Guid MemberId)>();
        var unit = services.GetRequiredService<IUnitOfWork>();
        await unit.ExecuteInTransactionAsync(_ =>
        {
            db.AddRange(companies);
            for (var index = 0; index < Count; index++)
            {
                var role = Role.Create($"Rol {index + 1:D3}", null, RoleScope.Organization, null, [Permissions.Users.Read]).Value;
                var companyRole = Role.Create($"Equipo {index + 1:D3}", null, RoleScope.AnyCompany, null,
                    [Permissions.Company.Members.Read]).Value;
                var domain = TenantDomain.Create(tenantId,
                    OrganizationEmailDomain.Create($"d{index + 1:D3}-{tenantId:N}.example").Value,
                    $"token-{index + 1:D3}", nowUtc).Value;
                var user = ApplicationUser.Create($"Persona {index + 1:D3}", "es-AR", Zone, nowUtc).Value;
                var method = LoginMethod.CreateEmail(user.Id, Email.Create($"persona{index + 1:D3}-{tenantId:N}@example.test").Value);
                method.Verify(nowUtc);
                Assert.True(method.MakePrimary().IsSuccess);
                user.Email = method.Value;
                var member = Member.Invite(user.Id);
                Assert.True(member.Activate(nowUtc).IsSuccess);
                db.AddRange(role, companyRole, domain, user, method, member,
                    RoleAssignment.Assign(member.Id, role.Id, RoleScope.Organization, null, null).Value,
                    CompanyMembership.Create(companies[0].Id, member.Id).Value,
                    RoleAssignment.Assign(member.Id, companyRole.Id, RoleScope.AnyCompany, null, companies[0].Id).Value);
                actors.Add((user.Id, member.Id));
                if (index > 0) db.Add(CompanyMembership.Create(companies[index].Id, member.Id).Value);
            }
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, Ct);
        // El interceptor audita las altas como Sistema. Las 110 acciones de personas van después para
        // que ambas páginas resuelvan miembros, independientemente del orden de los identificadores.
        await unit.ExecuteInTransactionAsync(async ct =>
        {
            var lastUtc = await db.Set<AuditEntry>().MaxAsync(entry => entry.OccurredAtUtc, ct);
            foreach (var (index, actor) in actors.Index())
                db.Add(AuditEntry.Create(tenantId, AuditActorKind.User, actor.UserId, AuditAction.Updated,
                    nameof(Member), actor.MemberId, "{}", lastUtc.AddMicroseconds(index + 1)));
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        return (companies[0].Id, companies[1].Id);
    }
}
