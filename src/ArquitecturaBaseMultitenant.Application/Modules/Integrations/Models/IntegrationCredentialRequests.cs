using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

public sealed record ListIntegrationCredentialsRequest : PagedRequest
{
    public IntegrationCredentialStatus? Status { get; init; }
}

public sealed record ListIntegrationCompaniesRequest : PagedRequest;

public sealed record ListIntegrationRolesRequest : PagedRequest
{
    public Guid? CompanyId { get; init; }
}

public sealed record IntegrationCredentialRoleInput(Guid? RoleId, Guid? CompanyId);

public sealed record CreateIntegrationCredentialRequest(string? Name, string? Description,
    IReadOnlyList<IntegrationCredentialRoleInput>? Roles, int? ExpiresInDays);

public sealed record UpdateIntegrationCredentialRequest(Guid Id, string? Name, string? Description,
    IReadOnlyList<IntegrationCredentialRoleInput>? Roles, uint? Version);

public sealed record RotateIntegrationCredentialRequest(Guid Id, int? ExpiresInDays, uint? Version);

public sealed record RevokeIntegrationCredentialRequest(Guid Id, uint? Version);
