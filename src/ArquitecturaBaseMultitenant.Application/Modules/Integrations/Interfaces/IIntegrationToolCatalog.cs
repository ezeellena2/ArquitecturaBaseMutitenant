using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces;

/// <summary>Proyección descriptiva del servidor MCP instalado. No permite ejecutar las herramientas.</summary>
public interface IIntegrationToolCatalog
{
    Task<IReadOnlyList<IntegrationToolResponse>> DescribeAsync(IntegrationCapabilityCaller.Discovery? discovery,
        bool selected, CancellationToken cancellationToken);
}
