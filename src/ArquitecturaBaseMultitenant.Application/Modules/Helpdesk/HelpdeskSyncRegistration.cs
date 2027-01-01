using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;

/// <summary>El catálogo declara el contrato instalado aunque el proveedor todavía no esté habilitado.</summary>
public static class HelpdeskSyncRegistration
{
    /// <summary>Solo el montaje de simulación proporciona los tres clientes de la conciliación.</summary>
    public static void AddHelpdeskIncidentStepForSimulation(this IServiceCollection services) =>
        services.AddScoped<IHelpdeskIncidentSyncStep, HelpdeskIncidentReconciliationStep>();

    public static IServiceCollection AddHelpdeskSync(this IServiceCollection services)
    {
        services.AddWorkContributor<HelpdeskQueuedMessageContributor>();
        services.AddScoped<HelpdeskSyncGuard>();
        services.AddScoped<IHelpdeskSyncService, HelpdeskSyncService>();
        services.AddScoped<IHelpdeskWebhookService, HelpdeskWebhookService>();
        services.TryAddScoped<HelpdeskTicketIssuer>();
        services.AddScoped<IHelpdeskReconcileService, HelpdeskReconcileService>();
        services.AddScoped<IOrganizationTurnWork<SyncHelpdeskRequests>>(p => p.GetRequiredService<IHelpdeskSyncService>());
        services.AddScoped<IHelpdeskTurnWriter, HelpdeskTurnWriter>();
        services.AddScoped<IModuleActivationObserver, HelpdeskActivationObserver>();
        return services;
    }
}
