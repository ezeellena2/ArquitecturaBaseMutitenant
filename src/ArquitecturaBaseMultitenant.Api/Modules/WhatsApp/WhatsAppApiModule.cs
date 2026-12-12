using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;

/// <summary>Compone contratos/rutas de la capa Api; la disponibilidad viene del puerto del módulo.</summary>
public static class WhatsAppApiModule
{
    public const string WebhookRoute = "WhatsApp.Webhook";
    public const string ManagementRoute = "WhatsApp.Management";

    public static IServiceCollection AddWhatsAppModule(this IServiceCollection services)
    {
        services.AddScoped<Filters.WhatsAppWebhookFilter>();
        services.AddScoped<IMcpActionWriter, WhatsAppConfigurationMcpWriter>();
        services.AddOptions<Filters.WhatsAppChatUploadOptions>()
            .BindConfiguration(Filters.WhatsAppChatUploadOptions.Section)
            .Validate(Filters.WhatsAppChatUploadOptions.IsValid, "Invalid WhatsApp chat upload options.")
            .ValidateOnStart();
        services.AddSingleton<Filters.WhatsAppChatUploadQueue>();
        services.Configure<Microsoft.AspNetCore.Mvc.MvcOptions>(options => options.Filters.AddService<Filters.WhatsAppWebhookFilter>(order: -3000));
        services.AddSingleton<IInstalledModuleRouteAvailability, WebhookAvailability>();
        services.AddSingleton<ArquitecturaBaseMultitenant.Api.OpenApi.IHttpContractContributor, WhatsAppContractContributor>();
        services.AddSingleton<ArquitecturaBaseMultitenant.Api.OpenApi.IHttpContractContributor, WhatsAppAttentionContractContributor>();
        services.AddSingleton<IInstalledModuleRouteAvailability>(new RouteAvailability(ManagementRoute, true));
        services.AddScoped<IMcpActionWriter, WhatsAppUnansweredTopicMcpWriter>();
        // E9: el SDK y los marcos de Meta para el alta embebida entran a la CSP sólo con el módulo.
        services.AddSingleton<ArquitecturaBaseMultitenant.Api.Hosting.IContentSecurityPolicySource, Hosting.MetaContentSecurityPolicySource>();
        services.AddScoped<IMcpActionWriter, WhatsAppConfigurationMcpWriter>();
        return services;
    }

    private sealed record RouteAvailability(string Key, bool IsAvailable) : IInstalledModuleRouteAvailability;

    private sealed class WebhookAvailability(IWhatsAppAvailability availability) : IInstalledModuleRouteAvailability
    {
        public string Key => WebhookRoute;
        public bool IsAvailable => availability.IsWebhookEnabled;
    }
}
