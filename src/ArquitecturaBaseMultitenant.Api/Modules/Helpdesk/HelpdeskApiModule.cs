using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk;

/// <summary>Separa el acceso del operador de la recepción de señales firmadas del proveedor.</summary>
public static class HelpdeskApiModule
{
    internal const string ManagementRoute = "Helpdesk.Management";
    internal const string WebhookRoute = "Helpdesk.Webhook";

    public static IServiceCollection AddHelpdeskApiModule(this IServiceCollection services)
    {
        services.AddSingleton<HelpdeskUploadQueue>();
        services.AddScoped<IHelpdeskVideoSessionReader, HelpdeskVideoSessionReader>();
        services.AddSingleton<IHttpContractContributor, HelpdeskContractContributor>();
        services.AddScoped<IMcpActionWriter, HelpdeskMcpWriter>();
        services.AddScoped<IAssistantActionWriter, HelpdeskActionWriter>();
        services.AddScoped<IAssistantActionWriter, HelpdeskThreadActionWriter>();
        services.AddSingleton<IInstalledModuleRouteAvailability, ManagementAvailability>();
        services.AddSingleton<IInstalledModuleRouteAvailability, WebhookAvailability>();
        return services;
    }

    private sealed class ManagementAvailability(HelpdeskAvailability availability) : IInstalledModuleRouteAvailability
    {
        public string Key => ManagementRoute;
        public bool IsAvailable => availability.IsEnabled;
    }

    private sealed class WebhookAvailability(HelpdeskAvailability availability) : IInstalledModuleRouteAvailability
    {
        public string Key => WebhookRoute;
        public bool IsAvailable => availability.IsWebhookEnabled;
    }
}
