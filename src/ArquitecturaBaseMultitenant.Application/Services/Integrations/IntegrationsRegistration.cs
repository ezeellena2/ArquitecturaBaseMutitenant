using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Integrations;

public static class IntegrationsRegistration
{
    public static IServiceCollection AddIntegrations(this IServiceCollection services) =>
        services.AddSingleton<IFeatureDefinitionContributor, IntegrationsFeatureDefinitionContributor>();
}
