using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;

/// <summary>Guarda la prueba de autenticación y el pulso de uso dentro de la UoW del llamador.</summary>
public interface IIntegrationCredentialSecretRepository
{
    void Add(IntegrationCredentialSecret secret);

    Task<IntegrationCredentialSecret> GetForCredentialAsync(Guid credentialId, CancellationToken cancellationToken);

    Task RecordUseAsync(Guid credentialId, string prefix, DateTime utcNow, CancellationToken cancellationToken);
}
