using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;

/// <summary>
/// Circuito de clasificación a cargo de Plataforma. Nace sin efecto: hasta que haya conexión comprobada y presupuesto,
/// los pedidos salen sin clasificar. La infraestructura aporta la persistencia y el transporte.
/// </summary>
internal static class HelpdeskClassificationRegistration
{
    internal static void AddHelpdeskClassification(this IServiceCollection services)
    {
        services.AddSingleton(provider => provider.GetRequiredService<IOptions<HelpdeskOptions>>().Value.Classification.ToTariff());
        services.AddSingleton(provider => provider.GetRequiredService<OpenRouterClassificationTariff>().Route);
        services.AddScoped<HelpdeskClassificationTermsResolver>();
        services.AddScoped<HelpdeskClassificationAvailability>();
        services.AddScoped<IPlatformClassificationOfferService, PlatformClassificationOfferService>();
        services.AddScoped<IHelpdeskClassificationSettlementStep, HelpdeskClassificationSettlementStep>();
        services.AddScoped<HelpdeskClassificationOfferCreator>();
        services.AddScoped<HelpdeskClassificationOfferReader>();
        services.AddScoped<IHelpdeskClassificationOfferReader>(p => p.GetRequiredService<HelpdeskClassificationOfferReader>());
        services.AddHelpdeskClassificationSteps();
    }

    /// <summary>Solo los pasos del intento. Quien los monta aislados aporta la oferta, la ruta y la conexión.</summary>
    internal static void AddHelpdeskClassificationSteps(this IServiceCollection services)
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
        services.AddSingleton<PlatformClassificationOutageGuard>();
        services.AddScoped<HelpdeskClassificationRequester>();
    }
}
