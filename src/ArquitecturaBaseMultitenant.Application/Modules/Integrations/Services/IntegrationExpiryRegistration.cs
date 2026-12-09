using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal static class IntegrationExpiryRegistration
{
    internal static IServiceCollection AddIntegrationExpiry(this IServiceCollection services)
    {
        services.AddScoped<IIntegrationCredentialExpiryService, IntegrationCredentialExpiryService>();
        services.AddScoped<INotificationSource, IntegrationCredentialExpiryNotificationSource>();
        services.AddScoped<ILiveNoticeTopicGuard, IntegrationCredentialExpiryLiveNoticeGuard>();
        return services;
    }
}
