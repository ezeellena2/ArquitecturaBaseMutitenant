using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;

public interface IIntegrationCredentialRepository
{
    Task LockAsync(CancellationToken cancellationToken);

    Task<IntegrationCredential?> GetByIdAsync(Guid id, uint expectedVersion, CancellationToken cancellationToken);

    Task<IReadOnlyList<IntegrationCredentialRole>> ListAssignmentsAsync(Guid credentialId, CancellationToken cancellationToken);

    void Add(IntegrationCredential credential);

    void MarkUpdated(IntegrationCredential credential);

    void AddAssignments(IEnumerable<IntegrationCredentialRole> roles);

    void RemoveAssignments(IEnumerable<IntegrationCredentialRole> roles);
}
