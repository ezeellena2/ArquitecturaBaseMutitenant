using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Roles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Proyecta roles del tenant activo y mantiene el orden y búsqueda del catálogo.</summary>
internal sealed class RoleReader(ApplicationDbContext context, ITenantContext tenantContext,
    IEnumerable<IRoleUsageReader> moduleUsage) : IRoleReader
{
    private static readonly SortMap<RoleSortRow> Sort = new()
    {
        ["name"] = role => role.Name,
        ["type"] = role => role.IsSystemRole,
        ["scope"] = role => role.Scope,
        ["userCount"] = role => role.UserCount,
        ["permissions"] = role => role.PermissionCount,
        ["createdAtUtc"] = role => role.CreatedAtUtc,
    };

    // La columna «Permisos» cuenta los que valen en el alcance del rol: los de empresa en un rol de empresa y los demás en
    // uno de la organización. El rol de sistema de empresa trae además uno de la organización que no se muestra. Un código
    // retirado del catálogo, que un rol viejo todavía guarda, no vale ni se cuenta (KAN-886).
    private static readonly string[] OrganizationScoped = [.. Permissions.OrganizationScoped];
    private static readonly string[] CompanyScoped = [.. Permissions.CompanyScoped];

    private static readonly SortDescriptor DefaultSort = new("name", Descending: false);

    public async Task<RoleFilterCountsResponse> CountFiltersAsync(string? search, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var all = ApplyRoleFilters(tenantId, new ListRolesRequest());
        var total = await CountScopesAsync(all, cancellationToken);
        var filtered = ApplyRoleFilters(tenantId, new ListRolesRequest { Search = search });
        var matching = string.IsNullOrWhiteSpace(search) ? total : await CountScopesAsync(filtered, cancellationToken);
        var anyCompany = matching.GetValueOrDefault(RoleScope.AnyCompany);
        var companies = await filtered.Where(role => role.Scope == RoleScope.SpecificCompany && role.CompanyId != null)
            .GroupBy(role => role.CompanyId!.Value)
            .Select(group => new { CompanyId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.CompanyId, row => row.Count + anyCompany, cancellationToken);
        return new RoleFilterCountsResponse(ScopeCounts(matching), ScopeCounts(total), anyCompany, companies);
    }

    private static Task<Dictionary<RoleScope, int>> CountScopesAsync(IQueryable<Role> roles, CancellationToken ct) =>
        roles.GroupBy(role => role.Scope).Select(group => new { Scope = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Scope, row => row.Count, ct);

    private static RoleScopeCounts ScopeCounts(IReadOnlyDictionary<RoleScope, int> counts) =>
        new(counts.Values.Sum(), counts.GetValueOrDefault(RoleScope.Organization),
            counts.GetValueOrDefault(RoleScope.AnyCompany) + counts.GetValueOrDefault(RoleScope.SpecificCompany));

    public async Task<IReadOnlyList<RoleRow>> ListAllAsync(CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var roles = context.Roles.AsNoTracking().Where(role => role.TenantId == tenantId)
            .OrderBy(role => role.Name).ThenBy(role => role.Id);
        var rows = await Project(roles, tenantId)
            .ToArrayAsync(cancellationToken);
        return [.. rows.Select(SortPermissions)];
    }

    public async Task<PagedResult<RoleRow>> ListAsync(ListRolesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;
        var roles = ApplyRoleFilters(tenantId, request)
            .Select(role => new RoleSortRow
            {
                Id = role.Id,
                Name = role.Name,
                IsSystemRole = role.IsSystemRole,
                Scope = role.Scope,
                UserCount = context.RoleAssignments.Where(assignment => assignment.TenantId == tenantId
                    && assignment.RoleId == role.Id).Select(assignment => assignment.MemberId).Distinct().Count(),
                PermissionCount = role.Scope == RoleScope.Organization
                    ? role.Permissions.Count(code => OrganizationScoped.Contains(code))
                    : role.Permissions.Count(code => CompanyScoped.Contains(code)),
                CreatedAtUtc = role.CreatedAtUtc,
            })
            .ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, role => role.Id);
        var page = await roles.ToPagedResultAsync(request, cancellationToken);
        if (page.Items.Count == 0)
            return page.WithItems<RoleRow>([]);

        var roleIds = page.Items.Select(role => role.Id).ToArray();
        var rows = await Project(context.Roles.AsNoTracking().Where(role => roleIds.Contains(role.Id)), tenantId)
            .ToDictionaryAsync(role => role.Id, cancellationToken);
        return page.Map(role => SortPermissions(rows[role.Id]));
    }

    private IQueryable<Role> ApplyRoleFilters(Guid tenantId, ListRolesRequest request)
    {
        var roles = context.Roles.AsNoTracking().Where(role => role.TenantId == tenantId)
            .ApplySearch(request.Search, role => role.Name, role => role.Description);
        if (request.SystemRoleKey is { } systemKey)
            roles = roles.Where(role => role.IsSystemRole && role.Name == systemKey);
        roles = request.Scope switch
        {
            RoleScopeFilter.Organization => roles.Where(role => role.Scope == RoleScope.Organization),
            RoleScopeFilter.Company => roles.Where(role => role.Scope != RoleScope.Organization),
            _ => roles,
        };
        if (request.CompanyId is { } companyId)
            roles = roles.Where(role => role.Scope == RoleScope.AnyCompany
                || role.Scope == RoleScope.SpecificCompany && role.CompanyId == companyId);
        if (request.OnlyOwn)
            roles = roles.Where(role => role.Scope == RoleScope.SpecificCompany && role.CompanyId == request.CompanyId);
        return roles;
    }

    public async Task<RoleRow?> FindByIdAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var row = await Project(context.Roles.AsNoTracking().Where(role =>
            role.TenantId == tenantId && role.Id == roleId), tenantId).SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : SortPermissions(row);
    }

    public async Task<IReadOnlyList<RoleRow>> ListByIdsAsync(IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        if (roleIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        Guid[] ids = [.. roleIds.Distinct()];
        var rows = await Project(context.Roles.AsNoTracking().Where(role => role.TenantId == tenantId && ids.Contains(role.Id)), tenantId)
            .ToArrayAsync(cancellationToken);
        return [.. rows.Select(SortPermissions)];
    }

    public Task<bool> ExistsByNameAsync(string name, Guid? companyId, Guid? excludedRoleId,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        var tenantId = tenantContext.RequiredTenantId;
        var normalized = Role.NormalizeName(name);
        // También detecta roles ya guardados antes de colapsar espacios internos (p. ej. "VENTAS  SUR" frente a "VENTAS SUR").
        return context.Roles.AsNoTracking().AnyAsync(role => role.TenantId == tenantId
            && role.CompanyId == companyId
            && (excludedRoleId == null || role.Id != excludedRoleId)
            && (role.NormalizedName == normalized || Regex.Replace(role.NormalizedName, @"\s+", " ") == normalized),
            cancellationToken);
    }


    /// <summary>La misma cuenta que muestran la lista y la ficha (<see cref="Project"/>).</summary>
    public async Task<int> CountUsersAsync(Guid roleId, CancellationToken cancellationToken) =>
        (await FindByIdAsync(roleId, cancellationToken))?.UserCount ?? 0;

    public async Task<bool> HasModuleAssignmentsAsync(Guid roleId, CancellationToken cancellationToken)
    {
        foreach (var usage in moduleUsage)
            if (await usage.HasAssignmentsAsync(roleId, cancellationToken)) return true;
        return false;
    }

    public async Task<IReadOnlyList<Guid>> ListOrganizationRoleIdsAsync(Guid userId,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty) throw new ArgumentException("The user id cannot be empty.", nameof(userId));
        var tenantId = tenantContext.RequiredTenantId;
        return await (from assignment in context.RoleAssignments.AsNoTracking()
                      join member in context.Members.AsNoTracking()
                          on new { assignment.TenantId, assignment.MemberId }
                          equals new { member.TenantId, MemberId = member.Id }
                      join role in context.Roles.AsNoTracking()
                          on new { assignment.TenantId, assignment.RoleId } equals new { role.TenantId, RoleId = role.Id }
                      where assignment.TenantId == tenantId && member.UserId == userId
                          && member.Status == MemberStatus.Active
                          && assignment.CompanyId == null && role.Scope == RoleScope.Organization
                      select assignment.RoleId)
            .Distinct().ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> ListCompanyRoleIdsAsync(Guid userId,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty) throw new ArgumentException("The user id cannot be empty.", nameof(userId));
        var tenantId = tenantContext.RequiredTenantId;
        // Las mismas empresas que «Tus empresas» del inicio: membresía, miembro y empresa activos.
        var memberships = await ActiveUserCompanies.Of(context, tenantId, userId)
            .Select(company => new { company.CompanyId, company.MemberId })
            .ToArrayAsync(cancellationToken);
        if (memberships.Length == 0) return new Dictionary<Guid, IReadOnlyList<Guid>>();

        var companyIds = memberships.Select(row => row.CompanyId).Distinct().ToArray();
        var memberIds = memberships.Select(row => row.MemberId).Distinct().ToArray();
        var assigned = await CompanyRoleAssignments(tenantId, memberIds, companyIds).ToArrayAsync(cancellationToken);
        var valid = memberships.Select(row => (row.CompanyId, row.MemberId)).ToHashSet();
        return companyIds.ToDictionary(companyId => companyId, companyId => (IReadOnlyList<Guid>)assigned
            .Where(row => row.CompanyId == companyId && valid.Contains((row.CompanyId, row.MemberId)))
            .Select(row => row.RoleId).Distinct().ToArray());
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> ListPermissionsByRoleAsync(
        IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(roleIds);
        if (roleIds.Count == 0) return new Dictionary<Guid, IReadOnlyList<string>>();
        var tenantId = tenantContext.RequiredTenantId;
        Guid[] ids = [.. roleIds];
        var rows = await context.Roles.AsNoTracking().Where(role => role.TenantId == tenantId && ids.Contains(role.Id))
            .Select(role => new { role.Id, Permissions = role.Permissions.ToArray() })
            .ToArrayAsync(cancellationToken);
        return rows.ToDictionary(row => row.Id,
            row => (IReadOnlyList<string>)[.. row.Permissions.Order(StringComparer.Ordinal)]);
    }

    // Cuatro consultas sin importar cuántas personas tengan el rol: quiénes lo tienen, sus roles de organización, sus empresas
    // activas y sus roles en ellas, con las mismas reglas que ListOrganizationRoleIdsAsync y ListCompanyRoleIdsAsync.
    public async Task<IReadOnlyList<RoleHolderRow>> ListActiveHoldersAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var holders = await (from assignment in context.RoleAssignments.AsNoTracking()
                             join member in context.Members.AsNoTracking()
                                 on new { assignment.TenantId, assignment.MemberId }
                                 equals new { member.TenantId, MemberId = member.Id }
                             where assignment.TenantId == tenantId && assignment.RoleId == roleId
                                 && assignment.CompanyId == null
                                 && member.Status == MemberStatus.Active && member.UserId != null
                             select new { assignment.MemberId, UserId = member.UserId!.Value })
            .Distinct().ToArrayAsync(cancellationToken);
        return await RolesOfAsync(tenantId, [.. holders.Select(row => (row.MemberId, row.UserId))], cancellationToken);
    }

    // Las mismas consultas para las cuentas pedidas que son miembros activos, tengan o no algún rol.
    public async Task<IReadOnlyList<RoleHolderRow>> ListActiveMembersAsync(IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        if (userIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        Guid[] ids = [.. userIds.Distinct()];
        var members = await context.Members.AsNoTracking()
            .Where(member => member.TenantId == tenantId && member.Status == MemberStatus.Active
                && member.UserId != null && ids.Contains(member.UserId.Value))
            .Select(member => new { MemberId = member.Id, UserId = member.UserId!.Value })
            .ToArrayAsync(cancellationToken);
        return await RolesOfAsync(tenantId, [.. members.Select(row => (row.MemberId, row.UserId))], cancellationToken);
    }

    private async Task<IReadOnlyList<RoleHolderRow>> RolesOfAsync(Guid tenantId, (Guid MemberId, Guid UserId)[] holders,
        CancellationToken cancellationToken)
    {
        if (holders.Length == 0) return [];
        var memberIds = holders.Select(row => row.MemberId).ToArray();
        var organizationRoles = (await (from assignment in context.RoleAssignments.AsNoTracking()
                                        join role in context.Roles.AsNoTracking()
                                            on new { assignment.TenantId, assignment.RoleId }
                                            equals new { role.TenantId, RoleId = role.Id }
                                        where assignment.TenantId == tenantId && memberIds.Contains(assignment.MemberId)
                                            && assignment.CompanyId == null && role.Scope == RoleScope.Organization
                                        select new { assignment.MemberId, assignment.RoleId })
            .ToArrayAsync(cancellationToken)).ToLookup(row => row.MemberId, row => row.RoleId);
        var memberships = (await (from membership in context.CompanyMemberships.AsNoTracking()
                                  join company in context.Companies.AsNoTracking()
                                      on new { membership.TenantId, membership.CompanyId }
                                      equals new { company.TenantId, CompanyId = company.Id }
                                  where membership.TenantId == tenantId && memberIds.Contains(membership.MemberId)
                                      && membership.Status == CompanyMembershipStatus.Active
                                      && company.Status == CompanyStatus.Active
                                  select new { membership.MemberId, membership.CompanyId })
            .ToArrayAsync(cancellationToken)).Select(row => (row.MemberId, row.CompanyId)).ToHashSet();
        var companyIds = memberships.Select(row => row.CompanyId).Distinct().ToArray();
        var companyRoles = await CompanyRoleAssignments(tenantId, memberIds, companyIds).ToArrayAsync(cancellationToken);
        var byMember = companyRoles.Where(row => memberships.Contains((row.MemberId, row.CompanyId)))
            .ToLookup(row => row.MemberId);
        return [.. holders.Select(holder => new RoleHolderRow(holder.UserId,
            [.. organizationRoles[holder.MemberId].Distinct()],
            byMember[holder.MemberId].GroupBy(row => row.CompanyId).ToDictionary(group => group.Key,
                group => (IReadOnlyList<Guid>)[.. group.Select(row => row.RoleId).Distinct()])))];
    }

    // Personas asignadas a un rol (decisión 42): cada persona con una asignación del rol, activa, invitada o
    // desactivada. Mientras haya una, el rol no cambia dónde vale ni se borra (la clave foránea es Restrict).
    private IQueryable<RoleRow> Project(IQueryable<Role> roles, Guid tenantId) => roles.Select(role => new RoleRow(
        role.Id,
        role.Name,
        role.Description,
        role.Scope,
        role.CompanyId,
        role.IsSystemRole,
        context.RoleAssignments.Where(assignment => assignment.TenantId == tenantId && assignment.RoleId == role.Id)
            .Select(assignment => assignment.MemberId).Distinct().Count(),
        role.Permissions.ToArray(),
        role.Version,
        role.CreatedAtUtc,
        context.Companies.Where(company => company.TenantId == tenantId && company.Id == role.CompanyId)
            .Select(company => company.Name).FirstOrDefault()));

    // Un rol de empresa vale donde se asignó, mientras su alcance no haya cambiado por fuera del servicio.
    private IQueryable<CompanyRoleAssignment> CompanyRoleAssignments(Guid tenantId, Guid[] memberIds, Guid[] companyIds) =>
        from assignment in context.RoleAssignments.AsNoTracking()
        join role in context.Roles.AsNoTracking()
            on new { assignment.TenantId, assignment.RoleId } equals new { role.TenantId, RoleId = role.Id }
        where assignment.TenantId == tenantId && memberIds.Contains(assignment.MemberId)
            && assignment.CompanyId != null && companyIds.Contains(assignment.CompanyId.Value)
            && role.Scope != RoleScope.Organization
            && (role.Scope != RoleScope.SpecificCompany || role.CompanyId == assignment.CompanyId)
        select new CompanyRoleAssignment(assignment.MemberId, assignment.CompanyId!.Value, assignment.RoleId);

    private static RoleRow SortPermissions(RoleRow role) =>
        role with { Permissions = role.Permissions.Where(Permissions.All.Contains).Order(StringComparer.Ordinal).ToArray() };

    /// <summary>Un rol con lo que se ordena: sus datos y las dos cuentas que muestra la tabla.</summary>
    private sealed class RoleSortRow
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public bool IsSystemRole { get; init; }
        public RoleScope Scope { get; init; }
        public int UserCount { get; init; }
        public int PermissionCount { get; init; }
        public DateTime CreatedAtUtc { get; init; }
    }

    /// <summary>Un rol de empresa de un miembro, en la empresa donde se le asignó.</summary>
    private sealed record CompanyRoleAssignment(Guid MemberId, Guid CompanyId, Guid RoleId);
}
