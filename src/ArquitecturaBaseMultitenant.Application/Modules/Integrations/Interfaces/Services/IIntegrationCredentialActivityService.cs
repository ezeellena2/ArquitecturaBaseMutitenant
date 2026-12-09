namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;

public interface IIntegrationCredentialActivityService
{
    Task RecordUseAsync(Guid credentialId, string prefix, DateTime? lastUsedAtUtc, CancellationToken cancellationToken);
}
