using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Localization;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>Registra los servicios, pantallas y participantes de idempotencia del módulo Integraciones en Application.</summary>
public static class IntegrationsRegistration
{
    public static IServiceCollection AddIntegrations(this IServiceCollection services) =>
        services.AddSingleton<IFeatureDefinitionContributor, IntegrationsFeatureDefinitionContributor>()
            .AddSingleton<IErrorTextSource, IntegrationErrorTextSource>()
            .AddScoped<IAssistantScreenSource, IntegrationsScreenSource>()
            .AddScoped<IntegrationCredentialAuditWriter>()
            .AddScoped<IntegrationCredentialGuard>()
            .AddScoped<IntegrationCredentialIssuer>()
            .AddScoped<IntegrationCredentialScopeGuard>()
            .AddScoped<IntegrationCredentialWriter>()
            .AddScoped<IIntegrationCredentialService, IntegrationCredentialService>()
            .AddScoped<IIntegrationCredentialActivityService, IntegrationCredentialActivityService>()
            .AddScoped<IIntegrationToolsService, IntegrationToolsService>()
            .AddScoped<IDurableIdempotencyContributor, IntegrationCredentialReplayContributor>()
            .AddScoped<IntegrationCapabilityCaller>()
            .AddScoped<IDurableIdempotencyContributor, IntegrationRoleReplayContributor>()
            .AddScoped<IDurableIdempotencyContributor, IntegrationInvitationReplayContributor>()
            .AddScoped<IDurableIdempotencyContributor, IntegrationMemberRemovalReplayContributor>()
            .AddIntegrationExpiry()
            .AddIntegrationFeedback();
}
