using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;

/// <summary>Consulta de herramientas para quien administra integraciones en su organización.</summary>
public interface IIntegrationToolsService
{
    Task<Result<IntegrationToolsResponse>> ListAsync(Guid? credentialId, CancellationToken cancellationToken);
}
