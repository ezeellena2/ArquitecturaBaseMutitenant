using ArquitecturaBaseMultitenant.Api.Mcp;
namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

/// <summary>Registra los adaptadores que aplican acciones autorizadas desde las integraciones MCP.</summary>
internal static class McpActionWritersRegistration
{
    internal static void AddMcpActionWriters(this IServiceCollection services)
    {
        services.AddScoped<IMcpActionWriter, OrganizationBrandMcpWriter>();
        services.AddScoped<IMcpActionWriter, RoleMcpWriter>();
        services.AddScoped<IMcpActionWriter, OrganizationUserMcpWriter>();
        services.AddScoped<McpActionInvoker>();
    }
}
