using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Readers;

internal sealed class IntegrationRoleUsageReader(ApplicationDbContext context, ITenantContext tenantContext) : IRoleUsageReader
{
    public Task<bool> HasAssignmentsAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var tenantId = tenantContext.RequiredTenantId;
        // Una credencial vencida puede recuperar su acceso por rotación. Solo la baja es definitiva.
        return context.Set<IntegrationCredentialRole>().AnyAsync(assignment => assignment.TenantId == tenantId
            && assignment.RoleId == roleId && context.Set<IntegrationCredential>().Any(credential => credential.TenantId == tenantId
                && credential.Id == assignment.CredentialId && credential.RevokedAtUtc == null), cancellationToken);
    }
}
