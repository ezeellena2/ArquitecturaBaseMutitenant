using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using ArquitecturaBaseMultitenant.Infrastructure.StructuredData;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Persistencia, transporte y conciliación que usa la aplicación instalada con Soporte. No agrega dobles ni valores de prueba.</summary>
internal static class HelpdeskClassificationRegistration
{
    internal static void AddHelpdeskClassificationInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IPlatformClassificationStore, PlatformClassificationStore>();
        services.AddScoped<IPlatformClassificationOfferReader, PlatformClassificationOfferReader>();
        services.AddScoped<IPlatformClassificationOfferRepository, PlatformClassificationOfferRepository>();
        services.AddScoped<IPlatformClassificationBalanceReader, PlatformClassificationBalanceReader>();
        services.AddOpenRouterClassificationTransport();
        services.AddScoped<HelpdeskClassificationPendingReader>();
        services.AddScoped<IHelpdeskClassificationSettlement, HelpdeskClassificationSettlementRunner>();
    }
}
