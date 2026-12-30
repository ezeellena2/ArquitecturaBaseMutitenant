using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.Modules.Forms;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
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
        var services = InstalledModules();

        var repeated = services
            .Where(descriptor => descriptor.ServiceType == typeof(IMcpActionWriter))
            .GroupBy(descriptor => descriptor.ImplementationType)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key?.Name)
            .ToList();

        Assert.Empty(repeated);
    }

    [Theory]
    [InlineData("POST api/roles", typeof(RoleMcpWriter))]
    [InlineData("PUT api/roles/{id}", typeof(RoleMcpWriter))]
    [InlineData("DELETE api/roles/{id}", typeof(RoleMcpWriter))]
    [InlineData("POST api/users/invitations", typeof(OrganizationUserMcpWriter))]
    [InlineData("PUT api/users/{memberId}", typeof(OrganizationUserMcpWriter))]
    [InlineData("DELETE api/users/{memberId}", typeof(OrganizationUserMcpWriter))]
    public void Each_route_has_one_registered_adapter_and_one_channel_independent_writer(string route, Type adapter)
    {
        var registered = InstalledModules().Where(d => d.ServiceType == typeof(IMcpActionWriter))
            .Select(d => WithoutServices<IMcpActionWriter>(d.ImplementationType!));
        var writers = typeof(IMcpActionWriter).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(IAssistantActionWriter).IsAssignableFrom(type))
            .Select(WithoutServices<IAssistantActionWriter>);

        var mcp = Assert.Single(registered, writer => writer.SaveRoutes.Contains(route));
        Assert.IsType(adapter, mcp);
        var common = Assert.Single(writers, writer => writer.SaveRoutes.Contains(route));
        Assert.Equal(mcp.SaveRoutes, common.SaveRoutes);
    }

    // El inventario de arquitectura también necesita leer las rutas sin resolver los servicios de negocio.
    private static T WithoutServices<T>(Type type)
    {
        var constructor = Assert.Single(type.GetConstructors());
        return (T)constructor.Invoke(new object?[constructor.GetParameters().Length]);
    }

    private static ServiceCollection InstalledModules()
    {
        var services = new ServiceCollection();
        services.AddMcpActionWriters();
        services.AddWhatsAppModule();
        services.AddFormsModule();
        services.AddHelpdeskApiModule();
        return services;
    }
}
