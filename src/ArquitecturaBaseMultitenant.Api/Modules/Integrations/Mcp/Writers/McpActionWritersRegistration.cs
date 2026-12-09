using ArquitecturaBaseMultitenant.Api.Mcp;
namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

internal static class McpActionWritersRegistration
{
    internal static void AddMcpActionWriters(this IServiceCollection services)
    {
        services.AddScoped<IMcpActionWriter, RoleMcpWriter>();
        services.AddScoped<IMcpActionWriter, OrganizationUserMcpWriter>();
        services.AddScoped<McpActionInvoker>();
    }
}
