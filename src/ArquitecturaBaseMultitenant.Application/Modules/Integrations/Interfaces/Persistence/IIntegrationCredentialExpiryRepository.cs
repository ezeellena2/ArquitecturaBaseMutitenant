using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;

public interface IIntegrationCredentialExpiryRepository
{
    Task<IReadOnlyList<Guid>> ListOrganizationsAsync(DateTime nowUtc, DateTime cutoffUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<IntegrationCredentialExpiryRow>> ListWindowAsync(DateTime nowUtc, DateTime cutoffUtc, int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<IntegrationCredentialSecret>> LockUnreportedAsync(DateTime nowUtc, DateTime cutoffUtc, int limit,
        CancellationToken cancellationToken);
}
