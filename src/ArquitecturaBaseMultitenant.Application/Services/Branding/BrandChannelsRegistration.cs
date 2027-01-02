using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Registra las capacidades de la organización en el catálogo neutral de canales.</summary>
internal static class BrandChannelsRegistration
{
    internal static IServiceCollection AddBrandChannels(this IServiceCollection services)
    {
        services.AddScoped<IAssistantActionSource, OrganizationBrandActionSource>();
        services.AddScoped<IAssistantActionSource, OrganizationBrandImageActionSource>();
        services.AddScoped<IReadCapabilitySource, OrganizationBrandReadSource>();
        services.AddScoped<IAssistantScreenSource, OrganizationBrandScreenSource>();
        return services;
    }
}
