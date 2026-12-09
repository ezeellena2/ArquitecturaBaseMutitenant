using ArquitecturaBaseMultitenant.Application.Models.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Busca el índice de autenticación sin abrir un alcance de organización.</summary>
public interface IIntegrationCredentialSecretReader
{
    Task<IntegrationCredentialSecretRow?> FindByPrefixAsync(string prefix, CancellationToken cancellationToken);
}
