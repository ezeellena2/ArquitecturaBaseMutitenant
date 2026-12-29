using System.Security.Claims;
using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Companies;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Application.Services.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Organization;

/// <summary>
/// Comprueba el acceso y el alcance de cada permiso y que la empresa venga de la ruta. Una empresa que no es de
/// la organización activa falla como la que no existe (E9, CC2).
/// </summary>
public sealed class PermissionAuthorizationTests
{
    [Fact]
    public async Task Organization_permission_requires_business_access_and_known_grant()
    {
        var tenant = Guid.CreateVersion7();
        Assert.True(await AuthorizeAsync(PermissionPolicyProvider.OrganizationPrefix + "users.read",
            Access.Business, tenant, TenantKind.Business, organizationGrant: true));
        Assert.False(await AuthorizeAsync(PermissionPolicyProvider.OrganizationPrefix + "users.read",
            Access.Consumer, tenant, TenantKind.Personal, organizationGrant: true));
        Assert.False(await AuthorizeAsync(PermissionPolicyProvider.OrganizationPrefix + "unknown.read",
            Access.Business, tenant, TenantKind.Business));
    }

    [Theory]
    [InlineData(MemberStatus.Active, false, true)]
    [InlineData(MemberStatus.Active, true, true)]
    [InlineData(MemberStatus.Inactive, false, false)]
    [InlineData(null, false, false)]
    public async Task Only_active_members_can_request_help_without_an_organization_role(
        MemberStatus? status, bool companyRole, bool allowed)
    {
        var tenant = Guid.CreateVersion7();
        var roles = new Dictionary<Guid, IReadOnlyList<string>>();
        if (companyRole) roles.Add(Guid.CreateVersion7(), [Permissions.Company.Members.Read]);
        var cache = new CountingCache([], roles);
        var permissions = new PermissionService(cache, new TestTenantContext(tenant, TenantKind.Business), new ActiveCompanies(),
            TimeProvider.System, NullLogger<PermissionService>.Instance, accessStatus: new MemberAccess(tenant, status));
        var userId = Guid.CreateVersion7();
        var ct = TestContext.Current.CancellationToken;
        var grants = await permissions.GetBusinessPermissionsAsync(userId, ct);

        Assert.Empty(grants.Assigned);
        Assert.Empty(await permissions.GetAssignedOrganizationPermissionsAsync(userId, ct));
        Assert.Equal(allowed ? [Permissions.Helpdesk.Request] : Array.Empty<string>(), grants.Organization);
        Assert.Equal(roles.Count, grants.ByCompany.Count);
        Assert.False(await permissions.HasPermissionAsync(userId, Permissions.Helpdesk.ReadAll, ct));
        foreach (var policy in new[] { PermissionPolicyProvider.OrganizationPrefix + Permissions.Helpdesk.Request,
            new HasAnyPermissionAttribute(Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll).Policy! })
        {
            var result = await HandleAsync(policy, Access.Business, tenant, TenantKind.Business, permissions: permissions);
            Assert.Equal(allowed, result.HasSucceeded);
        }
    }

    [Theory]
    [InlineData(true, UserStatus.Active)]
    [InlineData(false, UserStatus.Suspended)]
    public async Task Neither_another_organization_nor_a_suspended_account_gets_support_from_membership(
        bool anotherOrganization, UserStatus account)
    {
        var tenant = Guid.CreateVersion7();
        var access = new MemberAccess(anotherOrganization ? Guid.CreateVersion7() : tenant, MemberStatus.Active, account);
        var permissions = new PermissionService(new CountingCache([], new Dictionary<Guid, IReadOnlyList<string>>()),
            new TestTenantContext(tenant, TenantKind.Business), new ActiveCompanies(), TimeProvider.System,
            NullLogger<PermissionService>.Instance, accessStatus: access);

        Assert.False(await permissions.HasPermissionAsync(Guid.CreateVersion7(), Permissions.Helpdesk.Request,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_helpdesk_integration_can_only_use_its_own_explicit_grants()
    {
        var tenant = Guid.CreateVersion7();
        var credential = Guid.CreateVersion7();
        var ct = TestContext.Current.CancellationToken;
        foreach (var grants in new IReadOnlyList<string>[] { [], [Permissions.Helpdesk.ReadAll], [Permissions.Helpdesk.Request] })
        {
            var permissions = new PermissionService(new CountingCache([], new Dictionary<Guid, IReadOnlyList<string>>()),
                new TestTenantContext(tenant, TenantKind.Business), new ActiveCompanies(), TimeProvider.System,
                NullLogger<PermissionService>.Instance, new IntegrationGrants(grants),
                accessStatus: new MemberAccess(tenant, MemberStatus.Active));

            Assert.Equal(grants, (await permissions.GetIntegrationPermissionsAsync(credential, ct)).Organization);
        }
    }

    private sealed class MemberAccess(Guid organization, MemberStatus? status, UserStatus account = UserStatus.Active) : IAccessStatusCache
    {
        public Task<UserStatus?> GetUserStatusAsync(Guid userId, CancellationToken ct) =>
            Task.FromResult<UserStatus?>(account);

        public Task<MemberStatus?> GetMemberStatusAsync(Guid userId, Guid tenantId, TenantKind kind, CancellationToken ct) =>
            Task.FromResult(tenantId == organization && kind == TenantKind.Business ? status : null);
    }

    private sealed class IntegrationGrants(IReadOnlyList<string> grants) : IIntegrationPermissionReader
    {
        public Task<IntegrationPermissionGrantsRow?> FindActiveGrantsAsync(Guid credentialId, CancellationToken ct) =>
            Task.FromResult<IntegrationPermissionGrantsRow?>(new(grants, new Dictionary<Guid, IReadOnlyList<string>>()));
    }

    [Theory]
    [InlineData(Permissions.Users.Read, true)]
    [InlineData(Permissions.Roles.Read, true)]
    [InlineData(Permissions.Companies.Read, false)]
    public async Task Either_organization_permission_is_enough_with_one_read_per_projection(string grant, bool allowed)
    {
        var tenant = Guid.CreateVersion7();
        var cache = new CountingCache([grant], new Dictionary<Guid, IReadOnlyList<string>>());
        var permissions = new PermissionService(cache, new TestTenantContext(tenant, TenantKind.Business), new ActiveCompanies(),
            TimeProvider.System, NullLogger<PermissionService>.Instance);
        var policy = new HasAnyPermissionAttribute(Permissions.Users.Read, Permissions.Roles.Read).Policy!;

        var result = await HandleAsync(policy, Access.Business, tenant, TenantKind.Business, permissions: permissions);

        Assert.Equal(allowed, result.HasSucceeded);
        Assert.Equal(1, cache.OrganizationReads);
        Assert.InRange(cache.CompanyReads, 0, 1);
        Assert.False((await HandleAsync(policy, Access.Consumer, tenant, TenantKind.Personal, permissions: permissions)).HasSucceeded);
        Assert.False((await HandleAsync(policy, Access.Platform, null, null, permissions: permissions)).HasSucceeded);
        Assert.False((await HandleAsync(policy, Access.Business, null, TenantKind.Business, permissions: permissions)).HasSucceeded);
        Assert.Equal(1, cache.OrganizationReads);
    }

    [Theory]
    [InlineData("users.read|company.members.read")]
    [InlineData("platform.tenants.read|users.read")]
    [InlineData("unknown.read|users.read")]
    [InlineData("users.read|roles.read|companies.read")]
    [InlineData("users.read|")]
    [InlineData("users.read")]
    public async Task The_alternative_requires_exactly_two_catalogued_organization_permissions(string suffix)
    {
        var provider = new PermissionPolicyProvider(Options.Create(new AuthorizationOptions()));
        Assert.Null(await provider.GetPolicyAsync(PermissionPolicyProvider.AnyOrganizationPrefix + suffix));
    }

    [Fact]
    public async Task Company_permission_requires_company_route_and_grant_for_that_company()
    {
        var tenant = Guid.CreateVersion7();
        var company = Guid.CreateVersion7();
        Assert.True(await AuthorizeAsync(PermissionPolicyProvider.CompanyPrefix + "company.members.read",
            Access.Business, tenant, TenantKind.Business, companyGrant: true, companyId: company));
        Assert.False(await AuthorizeAsync(PermissionPolicyProvider.CompanyPrefix + "company.members.read",
            Access.Business, tenant, TenantKind.Business, companyGrant: true));
        Assert.False(await AuthorizeAsync(PermissionPolicyProvider.CompanyPrefix + "company.members.read",
            Access.Consumer, tenant, TenantKind.Personal, companyGrant: true, companyId: company));
    }

    // La ficha de una empresa: la abre quien ve todas las empresas y quien tiene el permiso en esa empresa (B4).
    [Fact]
    public async Task Company_permission_with_an_organization_alternative_accepts_either_grant()
    {
        var tenant = Guid.CreateVersion7();
        var company = Guid.CreateVersion7();
        var policy = new HasCompanyPermissionAttribute("company.members.read", organizationPermission: "companies.read")
            .Policy!;
        Assert.True(await AuthorizeAsync(policy, Access.Business, tenant, TenantKind.Business,
            organizationGrant: true, companyId: company));
        Assert.True(await AuthorizeAsync(policy, Access.Business, tenant, TenantKind.Business,
            companyGrant: true, companyId: company));
        Assert.False(await AuthorizeAsync(policy, Access.Business, tenant, TenantKind.Business, companyId: company));
        Assert.False(await AuthorizeAsync(policy, Access.Business, tenant, TenantKind.Business, companyGrant: true));
        Assert.False(await AuthorizeAsync(policy, Access.Consumer, tenant, TenantKind.Personal,
            organizationGrant: true, companyGrant: true, companyId: company));
    }

    /// <summary>
    /// Una lectura por requisito (base de la 12, `permisos.md`): con el servicio real, cada proyección cacheada (la de la
    /// organización y la de las empresas) se lee a lo sumo una vez, y la alternativa de organización se compara contra lo
    /// ya leído.
    /// </summary>
    [Theory]
    [InlineData("companies.read", "company.members.read", true, 1, 0)]
    [InlineData("users.read", "company.members.read", true, 1, 1)]
    // 260: «Administrar miembros» incluye «Ver miembros»; sin ninguno de los dos, la empresa no lo da.
    [InlineData("users.read", "company.members.manage", true, 1, 1)]
    [InlineData("users.read", "assistant.use", false, 1, 1)]
    public async Task A_company_requirement_reads_each_projection_at_most_once(string organizationRole, string companyRole,
        bool granted, int organizationReads, int companyReads)
    {
        var tenant = Guid.CreateVersion7();
        var company = Guid.CreateVersion7();
        var cache = new CountingCache([organizationRole], new Dictionary<Guid, IReadOnlyList<string>> { [company] = [companyRole] });
        var permissions = new PermissionService(cache, new TestTenantContext(tenant, TenantKind.Business), new ActiveCompanies(),
            TimeProvider.System, NullLogger<PermissionService>.Instance);
        var policy = new HasCompanyPermissionAttribute("company.members.read", organizationPermission: "companies.read").Policy!;

        var context = await HandleAsync(policy, Access.Business, tenant, TenantKind.Business, companyId: company,
            permissions: permissions);

        Assert.Equal(granted, context.HasSucceeded);
        Assert.Equal((organizationReads, companyReads), (cache.OrganizationReads, cache.CompanyReads));
    }

    [Fact]
    public async Task Platform_permission_requires_platform_access()
    {
        var tenant = Guid.CreateVersion7();
        Assert.True(await AuthorizeAsync(PermissionPolicyProvider.PlatformPrefix + "platform.tenants.read",
            Access.Platform, tenant, tenantKind: null, platformGrant: true));
        Assert.False(await AuthorizeAsync(PermissionPolicyProvider.PlatformPrefix + "platform.tenants.read",
            Access.Business, tenant, TenantKind.Business, platformGrant: true));
        Assert.False(await AuthorizeAsync(PermissionPolicyProvider.PlatformPrefix + "platform.unknown",
            Access.Platform, tenant, tenantKind: null));
    }

    // E9 (CC2): la empresa de otra organización responde 404 como la que no existe; la propia sin permiso, 403.
    [Fact]
    public async Task A_company_outside_the_organization_fails_as_not_found_and_an_own_one_as_forbidden()
    {
        var tenant = Guid.CreateVersion7();
        var company = Guid.CreateVersion7();
        var policy = PermissionPolicyProvider.CompanyPrefix + "company.members.read";

        var foreign = await HandleAsync(policy, Access.Business, tenant, TenantKind.Business, companyId: company,
            companyInOrganization: false);
        var own = await HandleAsync(policy, Access.Business, tenant, TenantKind.Business, companyId: company);

        Assert.Contains(foreign.FailureReasons, reason => reason is CompanyNotFoundReason);
        Assert.False(own.HasSucceeded);
        Assert.Empty(own.FailureReasons);
    }

    private static async Task<bool> AuthorizeAsync(string policyName, Access access, Guid? tenantId,
        TenantKind? tenantKind, bool organizationGrant = false, bool companyGrant = false,
        bool platformGrant = false, Guid? companyId = null) =>
        (await HandleAsync(policyName, access, tenantId, tenantKind, organizationGrant, companyGrant, platformGrant,
            companyId)).HasSucceeded;

    private static async Task<AuthorizationHandlerContext> HandleAsync(string policyName, Access access, Guid? tenantId,
        TenantKind? tenantKind, bool organizationGrant = false, bool companyGrant = false,
        bool platformGrant = false, Guid? companyId = null, bool companyInOrganization = true,
        IPermissionService? permissions = null)
    {
        var provider = new PermissionPolicyProvider(Options.Create(new AuthorizationOptions()));
        var policy = await provider.GetPolicyAsync(policyName);
        Assert.NotNull(policy);
        var current = new TestCurrentUser(access);
        var tenant = new TestTenantContext(tenantId, tenantKind);
        permissions ??= new TestPermissions(organizationGrant, companyGrant);
        var platformPermissions = new TestPlatformPermissions(platformGrant);
        var handler = new PermissionAuthorizationHandler(current, tenant, permissions, platformPermissions,
            new TestCompanies(companyInOrganization));
        var request = new DefaultHttpContext();
        if (companyId is { } id) request.Request.RouteValues["companyId"] = id.ToString("D");
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,
            Guid.CreateVersion7().ToString("D"))], "test"));
        var context = new AuthorizationHandlerContext(policy!.Requirements
            .Where(requirement => requirement is PermissionRequirement), principal, request);
        await handler.HandleAsync(context);
        return context;
    }

    private sealed class TestCurrentUser(Access access) : ICurrentUser
    {
        public Guid? UserId { get; } = Guid.CreateVersion7();
        public Access? Access { get; } = access;
    }

    private sealed class TestTenantContext(Guid? tenantId, TenantKind? tenantKind) : ITenantContext
    {
        public Guid? TenantId { get; } = tenantId;
        public TenantKind? TenantKind { get; } = tenantKind;
        public Guid RequiredTenantId => TenantId ?? throw new InvalidOperationException();
    }

    private sealed class TestPermissions(bool organizationGrant, bool companyGrant) : IPermissionService
    {
        public Task<IReadOnlyList<string>> GetAssignedOrganizationPermissionsAsync(Guid userId, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);

        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid userId, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyList<string>> GetCompanyPermissionsAsync(Guid userId, Guid companyId, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetPermissionsByCompanyAsync(Guid userId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<string>>>(new Dictionary<Guid, IReadOnlyList<string>>());
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken ct) => Task.FromResult(organizationGrant);
        public Task<bool> HasCompanyPermissionAsync(Guid userId, Guid companyId, string permission, CancellationToken ct) => Task.FromResult(companyGrant);
        public Task<bool> HasCompanyRequirementAsync(Guid userId, Guid companyId, string permission, string? organizationPermission,
            CancellationToken ct) => Task.FromResult(companyGrant || organizationPermission is not null && organizationGrant);
        public Task<BusinessPermissions> GetBusinessPermissionsAsync(Guid userId, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<bool> HasCompanyPermissionAsync(BusinessPermissions granted, Guid companyId, string permission,
            CancellationToken ct) => throw new NotSupportedException();
    }

    /// <summary>Las proyecciones cacheadas de la persona, contando cada lectura.</summary>
    private sealed class CountingCache(IReadOnlyList<string> organization, IReadOnlyDictionary<Guid, IReadOnlyList<string>> companies)
        : IRolePermissionCache
    {
        public int OrganizationReads { get; private set; }
        public int CompanyReads { get; private set; }

        public Task<IReadOnlyList<string>> GetOrganizationPermissionsAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
        {
            OrganizationReads++;
            return Task.FromResult(organization);
        }

        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> GetCompanyPermissionsAsync(Guid tenantId, Guid userId,
            CancellationToken cancellationToken)
        {
            CompanyReads++;
            return Task.FromResult(companies);
        }
    }

    private sealed class ActiveCompanies : ICompanyReader
    {
        public Task<IReadOnlyList<Application.Models.Tenancy.MemberDirectoryNameRow>> ListActiveChoicesAsync(
            IReadOnlySet<Guid>? permitted, int take, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> IsActiveAsync(Guid companyId, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<PagedResult<CompanyRow>> ListAsync(ListCompaniesRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<CompanyRow?> FindByIdAsync(Guid companyId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CompanyFilterCountsResponse> CountFiltersAsync(ListCompaniesRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> ExistsTaxIdAsync(string country, string type, string number, Guid? excludedCompanyId,
            CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class TestCompanies(bool inOrganization) : ICompanyService
    {
        public Task<Result<CompanyResponse>> GetAsync(Guid companyId, CancellationToken cancellationToken) =>
            Task.FromResult(inOrganization
                ? Result.Success(new CompanyResponse(companyId, "Propia", null, "UTC", CompanyStatus.Active, 1, 1, DateTime.UnixEpoch))
                : Result.Failure<CompanyResponse>(CompanyErrors.NotFound));
        public Task<Result<PagedResult<CompanyResponse>>> ListAsync(ListCompaniesRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result<CompanyFilterCountsResponse>> GetFilterCountsAsync(ListCompaniesRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result<Guid>> CreateAsync(CreateCompanyRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result<VersionResponse>> UpdateAsync(UpdateCompanyRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<Result<VersionResponse>> ChangeStatusAsync(ChangeCompanyStatusRequest request, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private sealed class TestPlatformPermissions(bool grant) : IPlatformPermissionService
    {
        public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);
        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken ct) => Task.FromResult(grant);
    }
}
