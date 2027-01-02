using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Views;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces;
using Microsoft.AspNetCore.Authentication;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;
using OpenIddict.Validation.AspNetCore;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>
/// Arma el servidor MCP de Integraciones: su ingreso con credencial y sus dos direcciones, <c>/mcp</c> y <c>/mcp/vistas</c>, cada una con sus
/// herramientas.
/// </summary>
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
        services.AddScoped<McpToolResults>();
        services.AddActionViews();
        services.AddMcpServer(options => options.ServerInfo = new Implementation
        {
            Name = "ArquitecturaBaseMultitenant",
            Version = "1.0.0",
        })
            .WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless)
            .WithListToolsHandler((request, ct) => ShowsViews(request.Services!)
                ? request.Services!.GetRequiredService<McpViewToolEndpoint>().ListAsync(ct)
                : request.Services!.GetRequiredService<McpToolEndpoint>().ListAsync(ct))
            .WithCallToolHandler((request, ct) => ShowsViews(request.Services!)
                ? request.Services!.GetRequiredService<McpViewToolEndpoint>().CallAsync(request.Params, request.Server.ClientCapabilities, ct)
                : request.Services!.GetRequiredService<McpToolEndpoint>().CallAsync(request.Params, ct))
            .WithListResourcesHandler((request, ct) => request.Services!.GetRequiredService<McpResourceEndpoint>().ListAsync(ct))
            .WithReadResourceHandler((request, ct) => request.Services!.GetRequiredService<McpResourceEndpoint>().ReadAsync(request.Params, ct));
        return services;
    }

    // Cada clase hace una cosa: revisar, dar opciones, confirmar, decir cómo quedó y entregar el archivo.
    private static void AddActionViews(this IServiceCollection services)
    {
        services.AddOptions<IntegrationViewOptions>().BindConfiguration(IntegrationViewOptions.SectionName)
            .Validate<IConfiguration>((options, configuration) => IntegrationViewOptions.IsValid(options) && IsList(configuration),
                "Invalid Integrations:Views:ConfirmingCredentials. Each item must be written as <credential id>:<secret prefix>.").ValidateOnStart();
        services.AddSingleton<McpViewFile>();
        services.AddScoped<McpViewCatalog>();
        services.AddScoped<McpReviewReceiptProtector>();
        services.AddScoped<McpActionReviewInvoker>();
        services.AddScoped<McpActionReviewTool>();
        services.AddScoped<McpViewReferenceReader>();
        services.AddScoped<McpActionChoicesTool>();
        services.AddScoped<McpActionConfirmTool>();
        services.AddScoped<McpActionStatusTool>();
        services.AddScoped<McpViewToolEndpoint>();
        services.AddScoped<McpResourceEndpoint>();
    }

    // Un valor suelto, sin su posición en la lista, no se lee: hay que avisarlo igual que uno mal escrito.
    private static bool IsList(IConfiguration configuration) =>
        string.IsNullOrEmpty(configuration[$"{IntegrationViewOptions.SectionName}:{nameof(IntegrationViewOptions.ConfirmingCredentials)}"]);

    // La dirección se mira en cada pedido: el servidor no guarda sesión.
    private static bool ShowsViews(IServiceProvider services) =>
        McpViewEndpoint.IsCurrent(services.GetRequiredService<IHttpContextAccessor>().HttpContext);

    internal static void MapIntegrationsMcp(this WebApplication app)
    {
        app.MapMcp(IntegrationCredentialMiddleware.Path).WithMetadata(new IntegrationCredentialEndpoint()).ExcludeFromDescription();
        app.MapMcp(McpViewEndpoint.Path).WithMetadata(new IntegrationCredentialEndpoint(), new McpViewEndpoint()).ExcludeFromDescription();
        // El archivo se lee al arrancar: si falta, el aviso queda en los registros antes del primer pedido.
        _ = app.Services.GetRequiredService<McpViewFile>();
    }
}
