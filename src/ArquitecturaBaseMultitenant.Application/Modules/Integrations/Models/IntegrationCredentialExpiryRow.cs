namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

public sealed record IntegrationCredentialExpiryRow(Guid CredentialId, string Name, DateTime ExpiresAtUtc);
