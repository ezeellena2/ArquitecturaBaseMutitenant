using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Readers;

internal sealed class IntegrationAuditActorReader(ApplicationDbContext context, ITenantContext tenant) : IIntegrationAuditActorReader
{
    public async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(IReadOnlyCollection<Guid> credentialIds,
        CancellationToken cancellationToken)
    {
        var tenantId = tenant.RequiredTenantId;
        return await context.Set<IntegrationCredential>().AsNoTracking()
            .Where(credential => credential.TenantId == tenantId && credentialIds.Contains(credential.Id))
            .ToDictionaryAsync(credential => credential.Id, credential => credential.Name, cancellationToken);
    }
}
