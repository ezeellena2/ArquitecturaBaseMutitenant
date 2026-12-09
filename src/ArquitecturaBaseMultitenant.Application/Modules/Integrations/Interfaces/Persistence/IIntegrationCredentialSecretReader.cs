using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;

/// <summary>Busca el índice de autenticación sin abrir un alcance de organización.</summary>
public interface IIntegrationCredentialSecretReader
{
    Task<IntegrationCredentialSecretRow?> FindByPrefixAsync(string prefix, CancellationToken cancellationToken);
}
