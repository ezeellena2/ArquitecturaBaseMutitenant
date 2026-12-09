using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Services.Integrations;

public static class IntegrationsRegistration
{
    public static IServiceCollection AddIntegrations(this IServiceCollection services) =>
        services.AddSingleton<IFeatureDefinitionContributor, IntegrationsFeatureDefinitionContributor>()
            .AddScoped<IntegrationCredentialAuditWriter>()
            .AddScoped<IntegrationCredentialGuard>()
            .AddScoped<IntegrationCredentialIssuer>()
            .AddScoped<IntegrationCredentialScopeGuard>()
            .AddScoped<IntegrationCredentialWriter>()
            .AddScoped<IIntegrationCredentialService, IntegrationCredentialService>()
            .AddScoped<IDurableIdempotencyContributor, IntegrationCredentialReplayContributor>();
}
