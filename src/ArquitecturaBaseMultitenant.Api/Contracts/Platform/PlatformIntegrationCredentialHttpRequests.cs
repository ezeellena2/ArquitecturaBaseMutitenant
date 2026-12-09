using ArquitecturaBaseMultitenant.Api.Contracts.Integrations;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Api.Contracts.Platform;

public sealed record PlatformIntegrationCredentialListHttpQuery(int? Page, int? PageSize,
    IntegrationCredentialStatus? Status);

public sealed record CreatePlatformIntegrationCredentialHttpRequest(string? Name, string? Description,
    IReadOnlyList<IntegrationCredentialRoleHttpInput>? Roles, int? ExpiresInDays, string? Reason);

public sealed record RotatePlatformIntegrationCredentialHttpRequest(int? ExpiresInDays, uint? Version, string? Reason);

public sealed record RevokePlatformIntegrationCredentialHttpRequest(uint? Version, string? Reason);
