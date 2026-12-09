using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Observability;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations;

internal static class IntegrationFeedbackRegistration
{
    internal static IServiceCollection AddIntegrationFeedbackStorage(this IServiceCollection services) =>
        services.AddScoped<IIntegrationFeedbackReader, IntegrationFeedbackReader>()
            .AddScoped<IIntegrationFeedbackRepository, IntegrationFeedbackRepository>()
            .AddSingleton<IIntegrationFeedbackMetrics, IntegrationFeedbackMetrics>();
}
