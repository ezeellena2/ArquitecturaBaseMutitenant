using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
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
        services.AddScoped<IOrganizationBrandImageService, OrganizationBrandImageService>();
        services.AddScoped<OrganizationBrandImageWriter>();
        services.AddScoped<BrandImageResolver>();
        services.AddScoped<OrganizationLetterheadBuilder>();
        services.AddScoped<IFileUseContributor, BrandFileUseContributor>();
        return services.AddBrandChannels();
    }
}
