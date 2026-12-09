using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;

public interface IIntegrationFeedbackReader
{
    Task<bool> ExistsCredentialAsync(Guid credentialId, CancellationToken cancellationToken);

    Task<PagedResult<IntegrationFeedbackRow>> ListAsync(Guid credentialId, ListIntegrationFeedbackRequest request,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListOrganizationsWithExpiredAsync(DateTime beforeUtc, CancellationToken cancellationToken);

    Task<int> FindRetentionDaysAsync(CancellationToken cancellationToken);
}
