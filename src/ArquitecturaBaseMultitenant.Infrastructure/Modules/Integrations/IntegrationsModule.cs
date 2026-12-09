using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations;

public static class IntegrationsModule
{
    public static IServiceCollection AddIntegrationsModule(this IServiceCollection services) => services
        .AddSingleton<IPersistenceModelContributor, IntegrationsModelContributor>()
        .AddScoped<IIntegrationCredentialSecretRepository, IntegrationCredentialSecretRepository>()
        .AddScoped<IIntegrationCredentialSecretReader, IntegrationCredentialSecretReader>()
        .AddScoped<IIntegrationCredentialReader, IntegrationCredentialReader>()
        .AddScoped<IIntegrationCredentialRepository, IntegrationCredentialRepository>()
        .AddScoped<IIntegrationPermissionReader, IntegrationPermissionReader>()
        .AddScoped<IRoleUsageReader, IntegrationRoleUsageReader>()
        .AddScoped<IIntegrationAuditActorReader, IntegrationAuditActorReader>()
        .AddIntegrationExpiry()
        .AddIntegrationFeedbackStorage();
}
