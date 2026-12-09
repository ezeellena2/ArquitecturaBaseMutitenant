namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

/// <summary>Referencia global mínima para comprobar un secreto antes de resolver el tenant.</summary>
public sealed record IntegrationCredentialSecretRow(Guid TenantId, Guid CredentialId, byte[] Hash,
    DateTime ExpiresAtUtc, DateTime? RevokedAtUtc, DateTime? LastUsedAtUtc);
