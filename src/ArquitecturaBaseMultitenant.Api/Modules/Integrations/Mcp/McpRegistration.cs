using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using Microsoft.AspNetCore.Authentication;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

internal static class McpRegistration
{
    internal static IServiceCollection AddIntegrationCredentialAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, IntegrationCredentialAuthenticationHandler>(
            IntegrationCredentialEndpoint.SchemeName, _ => { });
        return services;
    }

    internal static IServiceCollection AddIntegrationsMcp(this IServiceCollection services)
    {
        // No registrar cuerpos JSON-RPC ni excepciones del SDK con datos de las herramientas.
        services.AddLogging(logging => logging.AddFilter("ModelContextProtocol", LogLevel.None));
        services.AddScoped<IntegrationCapabilityCaller>();
        services.AddScoped<McpCapabilityCatalog>();
        services.AddScoped<McpToolEndpoint>();
        services.AddScoped<McpFeedbackTool>();
        services.AddMcpActionWriters();
        services.AddMcpServer(options => options.ServerInfo = new Implementation
        {
            Name = "ArquitecturaBaseMultitenant",
            Version = "1.0.0",
        })
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithListToolsHandler((request, ct) => request.Services!.GetRequiredService<McpToolEndpoint>().ListAsync(ct))
            .WithCallToolHandler((request, ct) => request.Services!.GetRequiredService<McpToolEndpoint>().CallAsync(request.Params, ct))
            .WithListResourcesHandler((_, _) => ValueTask.FromResult(new ListResourcesResult { Resources = [] }));
        return services;
    }

    internal static void MapIntegrationsMcp(this WebApplication app) =>
        app.MapMcp(IntegrationCredentialMiddleware.Path)
            .WithMetadata(new IntegrationCredentialEndpoint())
            .ExcludeFromDescription();
}
