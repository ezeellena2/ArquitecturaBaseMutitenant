using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;

/// <summary>Composición cerrada para una oferta de Plataforma. Solo el montaje con dobles aporta la conexión y el transporte.</summary>
internal static class HelpdeskClassificationRegistration
{
    internal static void AddHelpdeskClassificationOffers(this IServiceCollection services,
        HelpdeskClassificationPublication? publication = null)
    {
        if (publication is not null)
        {
            services.AddSingleton(publication);
            services.AddScoped<HelpdeskClassificationAvailability>();
        }
        services.AddScoped<HelpdeskClassificationOfferReader>();
        services.AddScoped<IHelpdeskClassificationOfferReader>(p => p.GetRequiredService<HelpdeskClassificationOfferReader>());
    }

    internal static void AddHelpdeskClassification(this IServiceCollection services)
    {
        services.AddScoped<HelpdeskClassificationReader>();
        services.AddScoped<IPlatformClassificationSource>(p => p.GetRequiredService<HelpdeskClassificationReader>());
        services.AddScoped<IHelpdeskClassificationOptionsReader>(p => p.GetRequiredService<HelpdeskClassificationReader>());
        services.AddScoped<IPlatformClassificationReader, PlatformClassificationResolver>();
        services.AddScoped<IOpenRouterUsageRepository, PlatformClassificationUsageWriter>();
        services.AddScoped<OpenRouterConnectionResolver>();
        services.AddScoped<OpenRouterUsageService>();
        services.AddScoped<IOpenRouterUsageService>(p => p.GetRequiredService<OpenRouterUsageService>());
        services.AddScoped<IOpenRouterReservedUsageSource>(p => p.GetRequiredService<OpenRouterUsageService>());
        services.AddScoped<OpenRouterReservedUsageGuard>();
        services.AddScoped<PlatformOpenRouterConnectionResolver>();
        services.AddScoped<IPlatformClassificationBudget, PlatformClassificationBudgetGuard>();
        services.AddScoped<IHelpdeskClassificationCatalog, HelpdeskClassificationCatalogGuard>();
        services.AddScoped<IHelpdeskClassificationSource, HelpdeskClassificationGuard>();
        services.AddScoped<HelpdeskClassificationRequester>();
    }
}
