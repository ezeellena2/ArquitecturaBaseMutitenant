using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces;
using Microsoft.AspNetCore.Authentication;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using OpenIddict.Validation.AspNetCore;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

internal static class McpRegistration
{
    internal static IServiceCollection AddIntegrationCredentialAuthentication(this IServiceCollection services)
    {
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, IntegrationCredentialAuthenticationHandler>(
            IntegrationCredentialEndpoint.SchemeName, _ => { });
        // El middleware MCP autentica después de la cuota IP. La autenticación general reutiliza ese resultado.
        services.Configure<OpenIddictValidationAspNetCoreOptions>(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme,
            options => options.ForwardDefaultSelector = context => IntegrationCredentialEndpoint.IsPost(context)
                ? IntegrationCredentialEndpoint.SchemeName : null);
        return services;
    }

    internal static IServiceCollection AddIntegrationsMcp(this IServiceCollection services)
    {
        // No registrar cuerpos JSON-RPC ni excepciones del SDK con datos de las herramientas.
        services.AddLogging(logging => logging.AddFilter("ModelContextProtocol", LogLevel.None));
        services.AddScoped<McpCapabilityCatalog>();
        services.AddScoped<IIntegrationToolCatalog>(provider => provider.GetRequiredService<McpCapabilityCatalog>());
        services.AddScoped<McpToolEndpoint>();
        services.AddScoped<McpFeedbackTool>();
        services.AddScoped<McpHelpTool>();
        services.AddMcpActionWriters();
        services.AddMcpServer(options => options.ServerInfo = new Implementation
        {
            Name = "ArquitecturaBaseMultitenant",
            Version = "1.0.0",
        })
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithListToolsHandler((request, ct) => request.Services!.GetRequiredService<McpToolEndpoint>().ListAsync(ct))
            .WithCallToolHandler((request, ct) => request.Services!.GetRequiredService<McpToolEndpoint>().CallAsync(request.Params, ct))
            .WithListResourcesHandler((request, ct) => request.Services!.GetRequiredService<McpHelpTool>().ListResourcesAsync(ct))
            .WithReadResourceHandler((request, ct) => request.Services!.GetRequiredService<McpHelpTool>().ReadResourceAsync(request.Params, ct));
        return services;
    }

    internal static void MapIntegrationsMcp(this WebApplication app) =>
        app.MapMcp(IntegrationCredentialMiddleware.Path)
            .WithMetadata(new IntegrationCredentialEndpoint())
            .ExcludeFromDescription();
}
