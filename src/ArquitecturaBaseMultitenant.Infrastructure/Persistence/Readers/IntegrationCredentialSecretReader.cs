using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Integrations;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

internal sealed class IntegrationCredentialSecretReader(ApplicationDbContext context) : IIntegrationCredentialSecretReader
{
    public Task<IntegrationCredentialSecretRow?> FindByPrefixAsync(string prefix, CancellationToken cancellationToken) =>
        context.Set<IntegrationCredentialSecret>().AsNoTracking().Where(row => row.Prefix == prefix)
            .Select(row => new IntegrationCredentialSecretRow(row.TenantId, row.CredentialId, row.Hash,
                row.ExpiresAtUtc, row.RevokedAtUtc, row.LastUsedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);
}
