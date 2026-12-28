using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

/// <summary>
/// Registra lo que avisa que una credencial está por vencer: la campana, el aviso en vivo y el mensaje que lo despierta a su hora.
/// </summary>
internal static class IntegrationExpiryRegistration
{
    internal static IServiceCollection AddIntegrationExpiry(this IServiceCollection services)
    {
        services.AddScoped<IntegrationCredentialExpiryIssuer>();
        services.AddScoped<IIntegrationCredentialExpiryService, IntegrationCredentialExpiryService>();
        services.AddScoped<IQueuedMessageConsumer<CheckIntegrationCredentialExpiries>>(
            provider => provider.GetRequiredService<IIntegrationCredentialExpiryService>());
        services.AddWorkContributor<IntegrationQueuedMessageContributor>();
        services.AddScoped<IModuleActivationObserver, IntegrationsModuleActivationObserver>();
        services.AddScoped<INotificationSource, IntegrationCredentialExpiryNotificationSource>();
        services.AddScoped<ILiveNoticeTopicGuard, IntegrationCredentialExpiryLiveNoticeGuard>();
        return services;
    }
}
