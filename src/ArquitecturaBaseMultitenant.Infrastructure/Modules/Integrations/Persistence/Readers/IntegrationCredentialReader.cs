using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Readers;

internal sealed class IntegrationCredentialReader(ApplicationDbContext context, ITenantContext tenantContext)
    : IIntegrationCredentialReader
{
    public async Task<PagedResult<IntegrationCredentialRow>> ListAsync(ListIntegrationCredentialsRequest request,
        DateTime utcNow, CancellationToken cancellationToken)
    {
        var credentials = ForTenant().ApplySearch(request.Search, row => row.Name, row => row.Description);
        credentials = ApplyStatus(credentials, request.Status, utcNow);
        var page = await Project(credentials.OrderBy(row => row.Name).ThenBy(row => row.Id), utcNow)
            .ToPagedResultAsync(request, cancellationToken);
        var roles = await ListRolesForCredentialsAsync(page.Items.Select(row => row.Id).ToArray(), cancellationToken);
        return page.Map(row => row with { Roles = RolesOf(roles, row.Id) });
    }

    public async Task<IntegrationCredentialRow?> FindByIdAsync(Guid id, DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var row = await Project(ForTenant().Where(credential => credential.Id == id), utcNow)
            .SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : row with { Roles = await ListRolesForCredentialAsync(id, cancellationToken) };
    }

    public async Task<IReadOnlyList<IntegrationCredentialRoleRow>> ListRolesForCredentialAsync(Guid credentialId,
        CancellationToken cancellationToken) =>
        RolesOf(await ListRolesForCredentialsAsync([credentialId], cancellationToken), credentialId);

    public Task<bool> ExistsActiveNameAsync(string normalizedName, Guid? excludedId, DateTime utcNow,
        CancellationToken cancellationToken) => ForTenant().AnyAsync(row => row.NormalizedName == normalizedName
            && row.Id != excludedId && row.RevokedAtUtc == null && row.ExpiresAtUtc > utcNow, cancellationToken);

    public Task<PagedResult<IntegrationCompanyOptionRow>> ListCompaniesAsync(ListIntegrationCompaniesRequest request,
        CancellationToken cancellationToken) =>
        ActiveCompanies().ApplySearch(request.Search, row => row.Name)
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new IntegrationCompanyOptionRow(row.Id, row.Name))
            .ToPagedResultAsync(request, cancellationToken);

    public async Task<IReadOnlyList<IntegrationCompanyOptionRow>> ListActiveCompaniesByIdsAsync(Guid[] companyIds,
        CancellationToken cancellationToken) =>
        await ActiveCompanies().Where(row => companyIds.Contains(row.Id))
            .Select(row => new IntegrationCompanyOptionRow(row.Id, row.Name)).ToArrayAsync(cancellationToken);

    public Task<PagedResult<IntegrationRoleOptionRow>> ListRolesAsync(ListIntegrationRolesRequest request,
        IReadOnlyList<string>? grantable, CancellationToken cancellationToken)
    {
        var roles = context.Roles.AsNoTracking().Where(row => row.Name != SystemRoles.TenantAdmin)
            .ApplySearch(request.Search, row => row.Name);
        roles = request.CompanyId is { } companyId
            ? roles.Where(row => row.Scope == RoleScope.AnyCompany || row.CompanyId == companyId)
            : roles.Where(row => row.Scope == RoleScope.Organization);
        if (grantable is not null)
        {
            var allowed = grantable.ToArray();
            roles = roles.Where(row => row.Permissions.All(permission => allowed.Contains(permission)));
        }

        return roles.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new IntegrationRoleOptionRow(row.Id, row.Name))
            .ToPagedResultAsync(request, cancellationToken);
    }

    private IQueryable<IntegrationCredential> ForTenant()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<IntegrationCredential>().AsNoTracking().Where(row => row.TenantId == tenantId);
    }

    private IQueryable<Company> ActiveCompanies() =>
        context.Companies.AsNoTracking().Where(company => company.Status == CompanyStatus.Active);

    private IQueryable<IntegrationCredentialRow> Project(IQueryable<IntegrationCredential> credentials, DateTime utcNow)
    {
        var secrets = context.Set<IntegrationCredentialSecret>().AsNoTracking();
        return from credential in credentials
               join secret in secrets on new { credential.TenantId, CredentialId = credential.Id }
                   equals new { secret.TenantId, secret.CredentialId }
               select new IntegrationCredentialRow(credential.Id, credential.Name, credential.Prefix, credential.Last4,
                   credential.RevokedAtUtc != null ? IntegrationCredentialStatus.Revoked
                       : credential.ExpiresAtUtc <= utcNow ? IntegrationCredentialStatus.Expired
                       : IntegrationCredentialStatus.Active,
                   credential.ExpiresAtUtc, secret.LastUsedAtUtc, credential.Version, credential.Description,
                   credential.CreatedAtUtc, credential.CreatorId, credential.CreatorKind, credential.RevokedAtUtc,
                   Array.Empty<IntegrationCredentialRoleRow>());
    }

    private static IQueryable<IntegrationCredential> ApplyStatus(IQueryable<IntegrationCredential> credentials,
        IntegrationCredentialStatus? status, DateTime utcNow) => status switch
        {
            IntegrationCredentialStatus.Active => credentials.Where(row => row.RevokedAtUtc == null && row.ExpiresAtUtc > utcNow),
            IntegrationCredentialStatus.Expired => credentials.Where(row => row.RevokedAtUtc == null && row.ExpiresAtUtc <= utcNow),
            IntegrationCredentialStatus.Revoked => credentials.Where(row => row.RevokedAtUtc != null),
            _ => credentials,
        };

    private async Task<IReadOnlyDictionary<Guid, IntegrationCredentialRoleRow[]>> ListRolesForCredentialsAsync(
        Guid[] credentialIds, CancellationToken cancellationToken)
    {
        if (credentialIds.Length == 0) return new Dictionary<Guid, IntegrationCredentialRoleRow[]>();
        var rows = await (from assignment in context.Set<IntegrationCredentialRole>().AsNoTracking()
                          where credentialIds.Contains(assignment.CredentialId)
                          join role in context.Roles.AsNoTracking() on new { assignment.TenantId, Id = assignment.RoleId }
                              equals new { role.TenantId, role.Id }
                          join company in context.Companies.AsNoTracking() on new { assignment.TenantId, Id = assignment.CompanyId }
                              equals new { company.TenantId, Id = (Guid?)company.Id } into companies
                          from company in companies.DefaultIfEmpty()
                          orderby role.Name, assignment.CompanyId, role.Id
                          select new
                          {
                              assignment.CredentialId,
                              Role = new IntegrationCredentialRoleRow(role.Id, role.Name, assignment.CompanyId,
                                  company == null ? null : company.Name),
                          }).ToArrayAsync(cancellationToken);
        return rows.GroupBy(row => row.CredentialId).ToDictionary(group => group.Key,
            group => group.Select(row => row.Role).ToArray());
    }

    private static IntegrationCredentialRoleRow[] RolesOf(IReadOnlyDictionary<Guid, IntegrationCredentialRoleRow[]> roles, Guid id)
        => roles.GetValueOrDefault(id) ?? [];
}
