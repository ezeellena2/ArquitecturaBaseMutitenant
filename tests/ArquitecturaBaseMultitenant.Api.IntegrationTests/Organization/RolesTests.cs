using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>Comprueba el contrato HTTP de Roles con una sesión real y una base PostgreSQL aislada.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class RolesTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Filtering_by_a_company_lists_its_roles_and_the_ones_valid_in_every_company()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var anonymous = await client.GetAsync("/api/roles/filter-counts", Ct);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        using var personal = await client.GetAsync("/api/roles/filter-counts", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, personal.StatusCode);
        var tenant = Tenant.CreateBusiness("Roles por empresa", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                    TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [account.UserId]);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        var north = await CreateCompanyAsync(client, "Delta Norte S.A.");
        var south = await CreateCompanyAsync(client, "Delta Sur S.R.L.");
        foreach (var (companyId, name) in new[] { (north, "Solo lectura Norte"), (south, "Solo lectura Sur") })
        {
            using var created = await AccountJourney.PostAsync(client, "/api/roles", new
            {
                name,
                description = (string?)null,
                scope = "SpecificCompany",
                companyId,
                permissions = new[] { Permissions.Company.Members.Read },
            }, Ct);
            Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        }

        // Tablero Roles, filtro «Vale en: Delta Norte S.A.»: su «Solo lectura» y el Administrador de «Cada empresa».
        var foreign = Tenant.CreateBusiness("Roles ajenos", requiresApproval: false);
        Assert.True(foreign.Activate().IsSuccess);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(foreign.Id);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                services.GetRequiredService<TenantSpaceProvisioner>().Stage(foreign,
                    TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [account.UserId]);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }
        using var response = await client.GetAsync($"/api/roles/paged?companyId={north:D}&pageSize=50", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        Assert.All(json.RootElement.GetProperty("items").EnumerateArray().Where(role => role.GetProperty("scope").GetString() == nameof(RoleScope.SpecificCompany)),
            role => Assert.Equal("Delta Norte S.A.", role.GetProperty("companyName").GetString()));
        var roles = json.RootElement.GetProperty("items").EnumerateArray()
            .Select(role => (Scope: role.GetProperty("scope").GetString(),
                Company: role.TryGetProperty("companyId", out var company) && company.ValueKind == JsonValueKind.String ? company.GetGuid() : (Guid?)null))
            .ToArray();
        Assert.Contains(roles, role => role.Scope == nameof(RoleScope.SpecificCompany) && role.Company == north);
        Assert.Contains(roles, role => role.Scope == nameof(RoleScope.AnyCompany));
        Assert.DoesNotContain(roles, role => role.Company == south);
        Assert.DoesNotContain(roles, role => role.Scope == nameof(RoleScope.Organization));

        using var countsResponse = await client.GetAsync("/api/roles/filter-counts?search=lectura", Ct);
        Assert.Equal(HttpStatusCode.OK, countsResponse.StatusCode);
        using var counts = JsonDocument.Parse(await countsResponse.Content.ReadAsStringAsync(Ct));
        Assert.Equal(2, counts.RootElement.GetProperty("matching").GetProperty("all").GetInt32());
        Assert.Equal(0, counts.RootElement.GetProperty("matching").GetProperty("organization").GetInt32());
        Assert.Equal(4, counts.RootElement.GetProperty("total").GetProperty("all").GetInt32());
        Assert.Equal(1, counts.RootElement.GetProperty("companies").GetProperty(north.ToString()).GetInt32());
        Assert.Equal(1, counts.RootElement.GetProperty("companies").GetProperty(south.ToString()).GetInt32());
        Assert.Equal(0, counts.RootElement.GetProperty("anyCompany").GetInt32());
        foreach (var path in new[] { $"/api/roles/paged?companyId={north:D}&onlyOwn=true", $"/api/companies/{north:D}/roles/paged?onlyOwn=true" })
        {
            using var own = await client.GetAsync(path, Ct);
            Assert.Equal(HttpStatusCode.OK, own.StatusCode);
            using var ownJson = JsonDocument.Parse(await own.Content.ReadAsStringAsync(Ct));
            var ownRole = Assert.Single(ownJson.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal("SpecificCompany", ownRole.GetProperty("scope").GetString());
            Assert.Equal(north, ownRole.GetProperty("companyId").GetGuid());
            Assert.Equal(1, ownJson.RootElement.GetProperty("totalCount").GetInt32());
        }
        using var missingCompany = await client.GetAsync("/api/roles/paged?onlyOwn=true", Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missingCompany.StatusCode);
    }

    [Fact]
    public async Task A_role_with_assigned_people_cannot_change_where_it_applies_but_one_without_people_can()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        using var colleagueClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var colleague = await AccountJourney.RegisterAsync(factory, colleagueClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Roles con personas", Ct);
        var colleagueMemberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, colleague.UserId, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        var north = await CreateCompanyAsync(client, "Delta Norte S.A.");
        var south = await CreateCompanyAsync(client, "Delta Sur S.R.L.");
        var assigned = await CreateRoleAsync(client, "Lectura Norte", north);
        var unassigned = await CreateRoleAsync(client, "Lectura libre", north);
        using var added = await AccountJourney.PostAsync(client, $"/api/companies/{north:D}/members",
            new { memberId = colleagueMemberId, roleIds = new[] { assigned } }, Ct);
        Assert.True(added.StatusCode == HttpStatusCode.NoContent, await added.Content.ReadAsStringAsync(Ct));

        // Como al borrar un rol con usuarios: el error aparece al guardar, con cuántas personas lo tienen.
        using var refused = await MoveRoleAsync(client, assigned, "Lectura Norte", south);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        using var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Ct));
        Assert.Equal(RoleErrors.ScopeChangeHasUsersCode, problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(1, problem.RootElement.GetProperty(RoleErrors.UserCountKey).GetInt32());
        using var assignedDetail = await client.GetAsync($"/api/roles/{assigned:D}", Ct);
        using var assignedJson = JsonDocument.Parse(await assignedDetail.Content.ReadAsStringAsync(Ct));
        Assert.Equal(north, assignedJson.RootElement.GetProperty("companyId").GetGuid());

        using var moved = await MoveRoleAsync(client, unassigned, "Lectura libre", south);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        using var movedDetail = await client.GetAsync($"/api/roles/{unassigned:D}", Ct);
        using var movedJson = JsonDocument.Parse(await movedDetail.Content.ReadAsStringAsync(Ct));
        Assert.Equal(south, movedJson.RootElement.GetProperty("companyId").GetGuid());
    }

    [Fact]
    public async Task Assigning_a_role_while_its_scope_changes_waits_and_is_rejected_by_the_new_scope()
    {
        // KAN-300: el cambio de alcance retiene su commit y la asignación tiene que leer el alcance nuevo.
        var roleId = Guid.Empty;
        var south = Guid.Empty;
        var hold = new CommitHold(context => roleId != Guid.Empty && context.ChangeTracker.Entries<Role>()
            .Any(entry => entry.Entity.Id == roleId && entry.Entity.CompanyId == south));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var colleagueClient = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var colleague = await AccountJourney.RegisterAsync(host, colleagueClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Alcance contra asignación", Ct);
        var colleagueMemberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, colleague.UserId, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        var north = await CreateCompanyAsync(client, "Delta Norte S.A.");
        south = await CreateCompanyAsync(client, "Delta Sur S.R.L.");
        var role = await CreateRoleAsync(client, "Lectura Norte", north);
        roleId = role;

        var (moved, added) = await hold.RaceAsync(host.Services,
            () => MoveRoleAsync(client, role, "Lectura Norte", south),
            () => AccountJourney.PostAsync(client, $"/api/companies/{north:D}/members",
                new { memberId = colleagueMemberId, roleIds = new[] { role } }, Ct),
            Ct);

        Assert.True(hold.SecondWaited, "Asignar el rol no esperó al cambio de su alcance.");
        using var movedResponse = await moved;
        Assert.Equal(HttpStatusCode.OK, movedResponse.StatusCode);
        using var addedResponse = await added;
        Assert.Equal(HttpStatusCode.BadRequest, addedResponse.StatusCode);
        using var problem = JsonDocument.Parse(await addedResponse.Content.ReadAsStringAsync(Ct));
        Assert.Equal(RoleAssignmentErrors.CompanyMismatchCode, problem.RootElement.GetProperty("code").GetString());
        using var detail = await client.GetAsync($"/api/roles/{role:D}", Ct);
        using var json = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Ct));
        Assert.Equal(0, json.RootElement.GetProperty("userCount").GetInt32());
    }

    [Fact]
    public async Task Changing_the_scope_while_the_role_is_being_assigned_waits_and_counts_the_new_person()
    {
        // KAN-300, al revés: la asignación retiene su commit y el cambio de alcance tiene que contarla.
        var roleId = Guid.Empty;
        var hold = new CommitHold(context => roleId != Guid.Empty && context.ChangeTracker.Entries<RoleAssignment>()
            .Any(entry => entry.Entity.RoleId == roleId));
        await using var host = factory.WithWebHostBuilder(hold.Install);
        using var client = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        using var colleagueClient = host.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(host, client, Ct);
        var colleague = await AccountJourney.RegisterAsync(host, colleagueClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Asignación contra alcance", Ct);
        var colleagueMemberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, colleague.UserId, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        var north = await CreateCompanyAsync(client, "Delta Norte S.A.");
        var south = await CreateCompanyAsync(client, "Delta Sur S.R.L.");
        var role = await CreateRoleAsync(client, "Lectura Norte", north);
        roleId = role;

        var (added, moved) = await hold.RaceAsync(host.Services,
            () => AccountJourney.PostAsync(client, $"/api/companies/{north:D}/members",
                new { memberId = colleagueMemberId, roleIds = new[] { role } }, Ct),
            () => MoveRoleAsync(client, role, "Lectura Norte", south),
            Ct);

        Assert.True(hold.SecondWaited, "Cambiar el alcance no esperó a la asignación del rol.");
        using var addedResponse = await added;
        Assert.Equal(HttpStatusCode.NoContent, addedResponse.StatusCode);
        using var movedResponse = await moved;
        Assert.Equal(HttpStatusCode.Conflict, movedResponse.StatusCode);
        using var problem = JsonDocument.Parse(await movedResponse.Content.ReadAsStringAsync(Ct));
        Assert.Equal(RoleErrors.ScopeChangeHasUsersCode, problem.RootElement.GetProperty("code").GetString());
        using var detail = await client.GetAsync($"/api/roles/{role:D}", Ct);
        using var json = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Ct));
        Assert.Equal(north, json.RootElement.GetProperty("companyId").GetGuid());
    }

    [Fact]
    public async Task A_role_held_only_by_an_invited_person_counts_as_assigned()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        await OrganizationJourney.StageAsync(factory, owner, "Rol de una invitada", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        var north = await CreateCompanyAsync(client, "Delta Norte S.A.");
        var south = await CreateCompanyAsync(client, "Delta Sur S.R.L.");
        var role = await CreateRoleAsync(client, "Lectura Norte", north);
        using var invited = await AccountJourney.PostAsync(client, "/api/users/invitations", new
        {
            email = "valentina.ruiz@example.test",
            roleIds = Array.Empty<Guid>(),
            companies = new[] { new { companyId = north, roleIds = new[] { role } } },
        }, Ct);
        Assert.True(invited.StatusCode == HttpStatusCode.Created, await invited.Content.ReadAsStringAsync(Ct));

        // Decisión 42: quien tiene el rol en una invitación pendiente cuenta como persona asignada.
        await AssertRoleIsHeldByOneAsync(client, role, "Lectura Norte", south);
    }

    [Fact]
    public async Task A_role_held_only_by_a_deactivated_person_counts_as_assigned()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        using var colleagueClient = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var colleague = await AccountJourney.RegisterAsync(factory, colleagueClient, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "Rol de un desactivado", Ct);
        var colleagueMemberId = await OrganizationJourney.AddActiveMemberAsync(factory, tenantId, colleague.UserId, Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        var north = await CreateCompanyAsync(client, "Delta Norte S.A.");
        var south = await CreateCompanyAsync(client, "Delta Sur S.R.L.");
        var role = await CreateRoleAsync(client, "Lectura Norte", north);
        using var added = await AccountJourney.PostAsync(client, $"/api/companies/{north:D}/members",
            new { memberId = colleagueMemberId, roleIds = new[] { role } }, Ct);
        Assert.True(added.StatusCode == HttpStatusCode.NoContent, await added.Content.ReadAsStringAsync(Ct));
        using var user = await client.GetAsync($"/api/users/{colleagueMemberId:D}", Ct);
        using var userJson = JsonDocument.Parse(await user.Content.ReadAsStringAsync(Ct));
        using var disabled = await client.PutAsJsonAsync($"/api/users/{colleagueMemberId:D}/status",
            new { isActive = false, version = userJson.RootElement.GetProperty("version").GetUInt32() }, Ct);
        Assert.True(disabled.StatusCode == HttpStatusCode.OK, await disabled.Content.ReadAsStringAsync(Ct));

        // Decisión 42: desactivarla no le quita el rol, que vuelve a valer si se la reactiva.
        await AssertRoleIsHeldByOneAsync(client, role, "Lectura Norte", south);
    }

    /// <summary>
    /// La ficha cuenta a esa persona, el rol no cambia dónde vale y borrarlo responde 409 con cuántas personas lo
    /// tienen, en lugar de chocar con la clave foránea de las asignaciones.
    /// </summary>
    private static async Task AssertRoleIsHeldByOneAsync(HttpClient client, Guid roleId, string name,
        Guid otherCompanyId)
    {
        using var detail = await client.GetAsync($"/api/roles/{roleId:D}", Ct);
        using var json = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Ct));
        Assert.Equal(1, json.RootElement.GetProperty("userCount").GetInt32());

        using var moved = await MoveRoleAsync(client, roleId, name, otherCompanyId);
        Assert.Equal(HttpStatusCode.Conflict, moved.StatusCode);
        Assert.Equal(RoleErrors.ScopeChangeHasUsersCode, await ProblemCodeAsync(moved));

        using var deleted = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"/api/roles/{roleId:D}")
        {
            Content = JsonContent.Create(new { version = json.RootElement.GetProperty("version").GetUInt32() }),
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, deleted.StatusCode);
        using var problem = JsonDocument.Parse(await deleted.Content.ReadAsStringAsync(Ct));
        Assert.Equal(RoleErrors.HasUsersCode, problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(1, problem.RootElement.GetProperty(RoleErrors.UserCountKey).GetInt32());
    }

    [Fact]
    public async Task A_role_name_repeats_across_companies_but_not_within_a_company_or_the_whole_organization()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        await OrganizationJourney.StageAsync(factory, owner, "Nombres de rol", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct);
        var north = await CreateCompanyAsync(client, "Delta Norte S.A.");
        var south = await CreateCompanyAsync(client, "Delta Sur S.R.L.");

        // Tablero Roles: cada empresa tiene su «Solo lectura».
        await CreateRoleAsync(client, "Solo lectura", north);
        await CreateRoleAsync(client, "Solo lectura", south);

        using var sameCompany = await PostRoleAsync(client, " solo LECTURA ", nameof(RoleScope.SpecificCompany), north);
        Assert.Equal(HttpStatusCode.Conflict, sameCompany.StatusCode);
        Assert.Equal(RoleErrors.AlreadyExistsCode, await ProblemCodeAsync(sameCompany));

        using var organizationRole = await PostRoleAsync(client, "Solo lectura", nameof(RoleScope.Organization), null);
        Assert.Equal(HttpStatusCode.Created, organizationRole.StatusCode);
        using var sameOrganization = await PostRoleAsync(client, "Solo lectura", nameof(RoleScope.Organization), null);
        Assert.Equal(HttpStatusCode.Conflict, sameOrganization.StatusCode);
        Assert.Equal(RoleErrors.AlreadyExistsCode, await ProblemCodeAsync(sameOrganization));
        // Los de cada empresa, sin una empresa en particular, comparten nombres con los de toda la organización.
        using var everyCompany = await PostRoleAsync(client, "Solo lectura", nameof(RoleScope.AnyCompany), null);
        Assert.Equal(HttpStatusCode.Conflict, everyCompany.StatusCode);
    }

    private static Task<HttpResponseMessage> PostRoleAsync(HttpClient client, string name, string scope,
        Guid? companyId) => AccountJourney.PostAsync(client, "/api/roles", new
        {
            name,
            description = (string?)null,
            scope,
            companyId,
            permissions = new[] { Permissions.Company.Members.Read },
        }, Ct);

    private static async Task<string?> ProblemCodeAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        return json.RootElement.GetProperty("code").GetString();
    }

    private static async Task<Guid> CreateRoleAsync(HttpClient client, string name, Guid companyId)
    {
        using var created = await AccountJourney.PostAsync(client, "/api/roles", new
        {
            name,
            description = (string?)null,
            scope = nameof(RoleScope.SpecificCompany),
            companyId,
            permissions = new[] { Permissions.Company.Members.Read },
        }, Ct);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return await created.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    private static async Task<HttpResponseMessage> MoveRoleAsync(HttpClient client, Guid roleId, string name,
        Guid companyId)
    {
        using var detail = await client.GetAsync($"/api/roles/{roleId:D}", Ct);
        using var json = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Ct));
        return await client.PutAsJsonAsync($"/api/roles/{roleId:D}", new
        {
            name,
            description = (string?)null,
            scope = nameof(RoleScope.SpecificCompany),
            companyId,
            permissions = new[] { Permissions.Company.Members.Read },
            version = json.RootElement.GetProperty("version").GetUInt32(),
        }, Ct);
    }

    private static async Task<Guid> CreateCompanyAsync(HttpClient client, string name)
    {
        using var created = await AccountJourney.PostAsync(client, "/api/companies", new
        {
            name,
            taxIdNumber = (string?)null,
            timeZoneId = "America/Argentina/Buenos_Aires",
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        return await created.Content.ReadFromJsonAsync<Guid>(Ct);
    }

    [Fact]
    public async Task Tenant_admin_reads_permissions_and_manages_roles_with_optimistic_concurrency()
    {
        using var client = factory.CreateClient(new()
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });
        var account = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenant = Tenant.CreateBusiness("Roles HTTP test", requiresApproval: false);
        Assert.True(tenant.Activate().IsSuccess);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenantScope = services.GetRequiredService<ITenantScope>().Enter(tenant.Id);
            await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(ct =>
            {
                services.GetRequiredService<TenantSpaceProvisioner>().Stage(tenant,
                    TenantSettings.Create("es-AR", "America/Argentina/Buenos_Aires", "ARS"), [account.UserId]);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        await AccountJourney.AuthorizeAsync(client, "business", Ct);

        using var meResponse = await client.GetAsync("/api/me", Ct);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);
        using var meJson = JsonDocument.Parse(await meResponse.Content.ReadAsStringAsync(Ct));
        Assert.Contains(meJson.RootElement.GetProperty("effectivePermissions").GetProperty("organization")
            .EnumerateArray().Select(permission => permission.GetString()),
            permission => permission == Permissions.Roles.Manage);

        using var permissionsResponse = await client.GetAsync("/api/permissions", Ct);
        Assert.Equal(HttpStatusCode.OK, permissionsResponse.StatusCode);
        using var permissionJson = JsonDocument.Parse(await permissionsResponse.Content.ReadAsStringAsync(Ct));
        Assert.Contains(permissionJson.RootElement.EnumerateArray()
            .SelectMany(group => group.GetProperty("permissions").EnumerateArray())
            .Select(permission => permission.GetProperty("code").GetString()),
            code => code == Permissions.Roles.Manage);

        using var listResponse = await client.GetAsync("/api/roles/paged?page=1&pageSize=10&search=TenantAdmin", Ct);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        using var pageJson = JsonDocument.Parse(await listResponse.Content.ReadAsStringAsync(Ct));
        var ownerRole = Assert.Single(pageJson.RootElement.GetProperty("items").EnumerateArray());
        Assert.True(ownerRole.GetProperty("isSystemRole").GetBoolean());
        // Tablero Roles: «Dueño · Tiene todos los permisos de la organización.»
        Assert.Equal("Tiene todos los permisos de la organización.", ownerRole.GetProperty("description").GetString());
        Assert.Equal(1, ownerRole.GetProperty("userCount").GetInt32());
        var ownerRoleId = ownerRole.GetProperty("id").GetGuid();

        using var organizationRolesResponse = await client.GetAsync("/api/roles/paged?scope=Organization", Ct);
        Assert.Equal(HttpStatusCode.OK, organizationRolesResponse.StatusCode);
        using var organizationRolesJson = JsonDocument.Parse(await organizationRolesResponse.Content.ReadAsStringAsync(Ct));
        Assert.All(organizationRolesJson.RootElement.GetProperty("items").EnumerateArray(), role =>
            Assert.Equal(nameof(RoleScope.Organization), role.GetProperty("scope").GetString()));

        using var companyRolesResponse = await client.GetAsync("/api/roles/paged?scope=Company", Ct);
        Assert.Equal(HttpStatusCode.OK, companyRolesResponse.StatusCode);
        using var companyRolesJson = JsonDocument.Parse(await companyRolesResponse.Content.ReadAsStringAsync(Ct));
        Assert.All(companyRolesJson.RootElement.GetProperty("items").EnumerateArray(), role =>
            Assert.NotEqual(nameof(RoleScope.Organization), role.GetProperty("scope").GetString()));
        Assert.NotEmpty(companyRolesJson.RootElement.GetProperty("items").EnumerateArray());

        var roleName = "Lectura " + Guid.NewGuid().ToString("N");
        using var created = await AccountJourney.PostAsync(client, "/api/roles", new
        {
            name = roleName,
            description = "Rol para el contrato de Roles",
            scope = "Organization",
            companyId = (Guid?)null,
            permissions = new[] { Permissions.Roles.Read },
        }, Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.NotNull(created.Headers.Location);

        var rolePath = created.Headers.Location!.IsAbsoluteUri
            ? created.Headers.Location.PathAndQuery
            : created.Headers.Location.OriginalString;
        using var detail = await client.GetAsync(rolePath, Ct);
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        using var detailJson = JsonDocument.Parse(await detail.Content.ReadAsStringAsync(Ct));
        Assert.Equal(roleName, detailJson.RootElement.GetProperty("name").GetString());
        var version = detailJson.RootElement.GetProperty("version").GetUInt32();

        using var missingVersion = await client.PutAsJsonAsync(rolePath, new
        {
            name = roleName + " editado",
            description = "Rol para el contrato de Roles",
            scope = "Organization",
            companyId = (Guid?)null,
            permissions = new[] { Permissions.Roles.Read },
        }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, missingVersion.StatusCode);

        var savedVersion = await SavedVersion.SaveTwiceAsync(sent => client.PutAsJsonAsync(rolePath, new
        {
            name = roleName + " editado",
            description = "Rol para el contrato de Roles",
            scope = "Organization",
            companyId = (Guid?)null,
            permissions = new[] { Permissions.Roles.Read },
            version = sent,
        }, Ct), version, Ct);

        using var staleUpdate = await client.PutAsJsonAsync(rolePath, new
        {
            name = roleName + " obsoleto",
            description = "Rol para el contrato de Roles",
            scope = "Organization",
            companyId = (Guid?)null,
            permissions = new[] { Permissions.Roles.Read },
            version,
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, staleUpdate.StatusCode);
        using var staleProblem = JsonDocument.Parse(await staleUpdate.Content.ReadAsStringAsync(Ct));
        Assert.Equal("General.ConcurrencyConflict", staleProblem.RootElement.GetProperty("code").GetString());

        using var currentDetail = await client.GetAsync(rolePath, Ct);
        using var currentJson = JsonDocument.Parse(await currentDetail.Content.ReadAsStringAsync(Ct));
        var currentVersion = currentJson.RootElement.GetProperty("version").GetUInt32();
        Assert.Equal(savedVersion, currentVersion);
        using var staleDelete = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, rolePath)
        {
            Content = JsonContent.Create(new { version }),
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, staleDelete.StatusCode);

        using var delete = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, rolePath)
        {
            Content = JsonContent.Create(new { version = currentVersion }),
        }, Ct);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);

        var systemRolePath = $"/api/roles/{ownerRoleId:D}";
        using var systemDelete = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, systemRolePath)
        {
            Content = JsonContent.Create(new { version = ownerRole.GetProperty("version").GetUInt32() }),
        }, Ct);
        Assert.Equal(HttpStatusCode.Forbidden, systemDelete.StatusCode);
    }

    [Fact]
    public async Task Repeated_spaces_are_collapsed_for_organizations_companies_and_roles_including_legacy_saved_roles()
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });
        var owner = await AccountJourney.RegisterAsync(factory, client, Ct);
        var tenantId = await OrganizationJourney.StageAsync(factory, owner, "  Grupo   Delta  ", Ct);
        await AccountJourney.AuthorizeAsync(client, "business", Ct, tenantId);

        using var settingsBefore = await client.GetAsync("/api/organization/settings", Ct);
        using var settingsBeforeJson = JsonDocument.Parse(await settingsBefore.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Grupo Delta", settingsBeforeJson.RootElement.GetProperty("name").GetString());

        using var renamed = await client.PutAsJsonAsync("/api/organization/settings", new
        {
            name = "  Grupo   Norte  ",
            defaultCulture = settingsBeforeJson.RootElement.GetProperty("defaultCulture").GetString(),
            defaultTimeZoneId = settingsBeforeJson.RootElement.GetProperty("defaultTimeZoneId").GetString(),
            defaultCurrency = settingsBeforeJson.RootElement.GetProperty("defaultCurrency").GetString(),
            version = settingsBeforeJson.RootElement.GetProperty("version").GetUInt32(),
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        using var settingsAfter = await client.GetAsync("/api/organization/settings", Ct);
        using var settingsAfterJson = JsonDocument.Parse(await settingsAfter.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Grupo Norte", settingsAfterJson.RootElement.GetProperty("name").GetString());

        var companyId = await CreateCompanyAsync(client, "  Delta   Sur  S.A. ");
        using var companyResponse = await client.GetAsync($"/api/companies/{companyId:D}", Ct);
        using var companyJson = JsonDocument.Parse(await companyResponse.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Delta Sur S.A.", companyJson.RootElement.GetProperty("name").GetString());

        using var firstRole = await PostRoleAsync(client, "  Ventas  Sur  ", nameof(RoleScope.Organization), null);
        Assert.Equal(HttpStatusCode.Created, firstRole.StatusCode);
        var roleId = await firstRole.Content.ReadFromJsonAsync<Guid>(Ct);
        using var roleDetail = await client.GetAsync($"/api/roles/{roleId:D}", Ct);
        using var roleJson = JsonDocument.Parse(await roleDetail.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Ventas Sur", roleJson.RootElement.GetProperty("name").GetString());

        // «Ventas  Sur» y «Ventas Sur» no pueden quedar como dos roles.
        using var duplicate = await PostRoleAsync(client, "Ventas Sur", nameof(RoleScope.Organization), null);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(RoleErrors.AlreadyExistsCode, await ProblemCodeAsync(duplicate));

        // Un rol ya guardado antes de este cambio con espacios repetidos también bloquea crear el equivalente y se limpia al editar.
        using var legacyCreate = await PostRoleAsync(client, "Cobranzas Sur", nameof(RoleScope.Organization), null);
        Assert.Equal(HttpStatusCode.Created, legacyCreate.StatusCode);
        var legacyId = await legacyCreate.Content.ReadFromJsonAsync<Guid>(Ct);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            using var tenant = services.GetRequiredService<ITenantScope>().Enter(tenantId);
            var updated = await services.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
            {
                var changed = await services.GetRequiredService<ApplicationDbContext>().Roles
                    .Where(role => role.Id == legacyId)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(role => role.Name, "Cobranzas  Sur")
                        .SetProperty(role => role.NormalizedName, "COBRANZAS  SUR"), ct);
                return Result.Success(changed);
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(updated.IsSuccess);
            Assert.Equal(1, updated.Value);
        }

        using var duplicateOfLegacy = await PostRoleAsync(client, "Cobranzas Sur", nameof(RoleScope.Organization), null);
        Assert.Equal(HttpStatusCode.Conflict, duplicateOfLegacy.StatusCode);
        Assert.Equal(RoleErrors.AlreadyExistsCode, await ProblemCodeAsync(duplicateOfLegacy));

        using var legacyDetail = await client.GetAsync($"/api/roles/{legacyId:D}", Ct);
        using var legacyJson = JsonDocument.Parse(await legacyDetail.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Cobranzas  Sur", legacyJson.RootElement.GetProperty("name").GetString());
        using var healed = await client.PutAsJsonAsync($"/api/roles/{legacyId:D}", new
        {
            name = "Cobranzas  Sur",
            description = "Cobranzas",
            scope = nameof(RoleScope.Organization),
            companyId = (Guid?)null,
            permissions = new[] { Permissions.Roles.Read },
            version = legacyJson.RootElement.GetProperty("version").GetUInt32(),
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, healed.StatusCode);
        using var healedDetail = await client.GetAsync($"/api/roles/{legacyId:D}", Ct);
        using var healedJson = JsonDocument.Parse(await healedDetail.Content.ReadAsStringAsync(Ct));
        Assert.Equal("Cobranzas Sur", healedJson.RootElement.GetProperty("name").GetString());
    }
}
