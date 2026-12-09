using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;
using ArquitecturaBaseMultitenant.Api.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations;

public static class IntegrationsApiModule
{
    internal const string ManagementRoute = "Integrations.Management";

    public static IServiceCollection AddIntegrationsApiModule(this IServiceCollection services)
    {
        services.AddSingleton<IHttpContractContributor, IntegrationsContractContributor>();
        services.AddSingleton<IInstalledModuleRouteAvailability>(new ManagementAvailability());
        return services.AddIntegrationCredentialAuthentication().AddIntegrationsMcp();
    }

    private sealed class ManagementAvailability : IInstalledModuleRouteAvailability
    {
        public string Key => ManagementRoute;
        public bool IsAvailable => true;
    }
}
