using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Readers;

internal sealed class IntegrationPermissionReader(ApplicationDbContext context, ITenantContext tenant, TimeProvider clock)
    : IIntegrationPermissionReader
{
    public async Task<IntegrationPermissionGrantsRow?> FindActiveGrantsAsync(Guid credentialId, CancellationToken cancellationToken)
    {
        if (tenant.TenantId is not { } organization || tenant.TenantKind != TenantKind.Business) return null;

        var now = clock.GetUtcNow().UtcDateTime;
        var active = await context.Set<IntegrationCredential>().AsNoTracking().AnyAsync(credential =>
            credential.TenantId == organization && credential.Id == credentialId && credential.RevokedAtUtc == null
            && credential.ExpiresAtUtc > now, cancellationToken);
        if (!active) return null;

        var rows = await (from assignment in context.Set<IntegrationCredentialRole>().AsNoTracking()
                          join role in context.Roles.AsNoTracking()
                              on new { assignment.TenantId, assignment.RoleId }
                              equals new { role.TenantId, RoleId = role.Id }
                          where assignment.TenantId == organization && assignment.CredentialId == credentialId
                              && (!role.IsSystemRole || role.Name != SystemRoles.TenantAdmin)
                              && (assignment.CompanyId == null ? role.Scope == RoleScope.Organization
                                  : (role.Scope == RoleScope.AnyCompany || role.CompanyId == assignment.CompanyId)
                                    && context.Companies.Any(company => company.TenantId == organization
                                        && company.Id == assignment.CompanyId && company.Status == CompanyStatus.Active))
                          select new { assignment.CompanyId, role.Permissions }).ToArrayAsync(cancellationToken);

        return new IntegrationPermissionGrantsRow(
            [.. rows.Where(row => row.CompanyId is null).SelectMany(row => row.Permissions)],
            rows.Where(row => row.CompanyId is not null).GroupBy(row => row.CompanyId!.Value)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.SelectMany(row => row.Permissions)]));
    }
}
