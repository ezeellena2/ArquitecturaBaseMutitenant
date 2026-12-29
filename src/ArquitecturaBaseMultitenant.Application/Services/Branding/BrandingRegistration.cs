using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Comparte el servicio de Marca y su escritor entre los canales de la organización.</summary>
internal static class BrandingRegistration
{
    internal static IServiceCollection AddBranding(this IServiceCollection services)
    {
        services.AddScoped<IOrganizationBrandService, OrganizationBrandService>();
        services.AddScoped<OrganizationBrandWriter>();
        return services.AddBrandChannels();
    }
}
