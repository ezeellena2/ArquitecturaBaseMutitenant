using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;

public interface IIntegrationFeedbackRetentionService
{
    Task<IReadOnlyList<Guid>> ListOrganizationIdsAsync(CancellationToken cancellationToken);

    Task<Result<int>> PurgeExpiredAsync(CancellationToken cancellationToken);
}
