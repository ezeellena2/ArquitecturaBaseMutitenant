using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Integrations;

/// <summary>
/// <see cref="McpActionInvoker"/> elige el escritor de una ruta con <c>SingleOrDefault</c>: si un módulo registra dos
/// veces el mismo escritor, toda escritura MCP de sus rutas tira una excepción en lugar de guardar.
/// </summary>
public sealed class McpActionWriterRegistrationTests
{
    [Fact]
    public void Each_mcp_action_writer_is_registered_only_once_across_the_installed_modules()
    {
        var services = new ServiceCollection();
        services.AddMcpActionWriters();
        services.AddWhatsAppModule();
        services.AddFormsModule();

        var repeated = services
            .Where(descriptor => descriptor.ServiceType == typeof(IMcpActionWriter))
            .GroupBy(descriptor => descriptor.ImplementationType)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key?.Name)
            .ToList();

        Assert.Empty(repeated);
    }
}
