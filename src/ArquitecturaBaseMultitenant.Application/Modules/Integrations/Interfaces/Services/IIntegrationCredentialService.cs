using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;

public interface IIntegrationCredentialService
{
    Task<Result<PagedResult<IntegrationCredentialRow>>> ListAsync(Guid? targetTenantId,
        ListIntegrationCredentialsRequest request, CancellationToken ct);

    Task<Result<IntegrationCredentialResponse>> GetAsync(Guid id, CancellationToken ct);

    Task<Result<IssuedIntegrationCredentialResponse>> CreateAsync(Guid? targetTenantId, string? reason,
        CreateIntegrationCredentialRequest request, CancellationToken ct);

    Task<Result<IntegrationCredentialResponse>> UpdateAsync(UpdateIntegrationCredentialRequest request, CancellationToken ct);

    Task<Result<IssuedIntegrationCredentialResponse>> RotateAsync(Guid? targetTenantId, string? reason,
        RotateIntegrationCredentialRequest request, CancellationToken ct);

    Task<Result> RevokeAsync(Guid? targetTenantId, string? reason, RevokeIntegrationCredentialRequest request,
        CancellationToken ct);

    Task<Result<PagedResult<IntegrationCompanyOptionRow>>> ListCompaniesAsync(Guid? targetTenantId,
        ListIntegrationCompaniesRequest request, CancellationToken ct);

    Task<Result<PagedResult<IntegrationRoleOptionRow>>> ListRolesAsync(Guid? targetTenantId,
        ListIntegrationRolesRequest request, CancellationToken ct);
}
