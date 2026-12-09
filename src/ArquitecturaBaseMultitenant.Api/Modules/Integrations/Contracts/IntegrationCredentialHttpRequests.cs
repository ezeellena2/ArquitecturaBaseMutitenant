using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Contracts;

public sealed record IntegrationCredentialListHttpQuery(int? Page, int? PageSize, string? Search,
    IntegrationCredentialStatus? Status);

public sealed record IntegrationFeedbackListHttpQuery(int? Page, int? PageSize);

public sealed record IntegrationCompanyListHttpQuery(int? Page, int? PageSize, string? Search);

public sealed record IntegrationRoleListHttpQuery(int? Page, int? PageSize, string? Search, Guid? CompanyId);

public sealed record IntegrationCredentialRoleHttpInput(Guid? RoleId, Guid? CompanyId);

public sealed record CreateIntegrationCredentialHttpRequest(string? Name, string? Description,
    IReadOnlyList<IntegrationCredentialRoleHttpInput>? Roles, int? ExpiresInDays);

public sealed record UpdateIntegrationCredentialHttpRequest(string? Name, string? Description,
    IReadOnlyList<IntegrationCredentialRoleHttpInput>? Roles, uint? Version);

public sealed record RotateIntegrationCredentialHttpRequest(int? ExpiresInDays, uint? Version);

public sealed record RevokeIntegrationCredentialHttpRequest(uint? Version);
