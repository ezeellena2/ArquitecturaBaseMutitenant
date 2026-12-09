using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;

public interface IIntegrationCredentialReader
{
    Task<PagedResult<IntegrationCredentialRow>> ListAsync(ListIntegrationCredentialsRequest request,
        DateTime utcNow, CancellationToken cancellationToken);

    Task<IntegrationCredentialRow?> FindByIdAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken);

    Task<IReadOnlyList<IntegrationCredentialRoleRow>> ListRolesForCredentialAsync(Guid credentialId,
        CancellationToken cancellationToken);

    Task<bool> ExistsActiveNameAsync(string normalizedName, Guid? excludedId, DateTime utcNow,
        CancellationToken cancellationToken);

    Task<PagedResult<IntegrationCompanyOptionRow>> ListCompaniesAsync(ListIntegrationCompaniesRequest request,
        CancellationToken cancellationToken);

    Task<PagedResult<IntegrationRoleOptionRow>> ListRolesAsync(ListIntegrationRolesRequest request,
        IReadOnlyList<string>? grantable, CancellationToken cancellationToken);

    Task<IReadOnlyList<IntegrationCompanyOptionRow>> ListActiveCompaniesByIdsAsync(Guid[] companyIds,
        CancellationToken cancellationToken);
}
