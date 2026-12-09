using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;

public interface IIntegrationFeedbackRepository
{
    Task<bool> LockActiveCredentialAsync(Guid credentialId, DateTime nowUtc, CancellationToken cancellationToken);

    void Add(IntegrationFeedback feedback);

    Task<int> RemoveExpiredBatchAsync(DateTime beforeUtc, int count, CancellationToken cancellationToken);
}
