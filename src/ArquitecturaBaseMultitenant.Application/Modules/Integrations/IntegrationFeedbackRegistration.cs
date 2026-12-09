using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations;

internal static class IntegrationFeedbackRegistration
{
    internal static IServiceCollection AddIntegrationFeedback(this IServiceCollection services) =>
        services.AddScoped<IIntegrationFeedbackService, IntegrationFeedbackService>()
            .AddScoped<IIntegrationFeedbackRetentionService, IntegrationFeedbackRetentionService>();
}
