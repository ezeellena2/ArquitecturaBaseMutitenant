using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.OrganizationSettings;

/// <summary>Registra la configuración de la organización y sus dominios, con su fuente de «Para resolver».</summary>
internal static class OrganizationSettingsRegistration
{
    internal static IServiceCollection AddOrganizationSettings(this IServiceCollection services)
    {
        services.AddScoped<IAssistantScreenSource, OrganizationSettingsScreenSource>();
        services.AddScoped<IAssistantScreenSource, ModuleScreenSource>();
        services.AddScoped<IReadCapabilitySource, OrganizationModuleReadSource>();
        services.AddScoped<IAssistantActionSource, ModuleActionSource>();
        services.AddScoped<IPendingItemSource, OrganizationDomainPendingItems>();
        services.AddScoped<IOrganizationSettingsService, OrganizationSettingsService>();
        services.AddScoped<IOrganizationModuleService, OrganizationModuleService>();
        services.AddScoped<OrganizationModuleWriter>();
        services.AddScoped<OrganizationModuleTrialWriter>();
        services.AddScoped<IOrganizationDomainService, OrganizationDomainService>();
        services.AddScoped<OrganizationDomainRegistrar>();
        services.AddScoped<OrganizationDomainVerifier>();
        services.AddScoped<OrganizationDomainRemover>();
        services.AddScoped<LoginMethodDomainLinker>();
        return services;
    }
}
