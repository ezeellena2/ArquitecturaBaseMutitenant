using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

/// <summary>Vista de la credencial, con el sufijo de reconocimiento y sin su prueba de autenticación.</summary>
public sealed record IntegrationCredentialRow(Guid Id, string Name, string Prefix, string Last4,
    IntegrationCredentialStatus Status, DateTime ExpiresAtUtc, DateTime? LastUsedAtUtc, uint Version,
    string? Description, DateTime CreatedAtUtc, Guid CreatorId, IntegrationCredentialCreatorKind CreatorKind,
    DateTime? RevokedAtUtc, IReadOnlyList<IntegrationCredentialRoleRow> Roles);

public sealed record IntegrationCredentialRoleRow(Guid RoleId, string RoleName, Guid? CompanyId, string? CompanyName);

public sealed record IntegrationCredentialResponse(IntegrationCredentialRow Credential, string CreatorName);

public sealed record IssuedIntegrationCredentialResponse(IntegrationCredentialResponse Credential, string Secret)
{
    public override string ToString() => nameof(IssuedIntegrationCredentialResponse);
}

public sealed record IntegrationCompanyOptionRow(Guid Id, string Name);

public sealed record IntegrationRoleOptionRow(Guid Id, string Name);
