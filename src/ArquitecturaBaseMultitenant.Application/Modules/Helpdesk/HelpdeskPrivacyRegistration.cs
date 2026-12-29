using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;

/// <summary>La salida y la baja siguen limpiando datos aunque la instalación no tenga habilitada la conexión con Jira.</summary>
public static class HelpdeskPrivacyRegistration
{
    public static IServiceCollection AddHelpdeskPrivacy(this IServiceCollection services)
    {
        services.AddScoped<IMembershipEndParticipant, HelpdeskMembershipEndParticipant>();
        services.AddScoped<IAccountDeletionParticipant, HelpdeskAccountDeletionParticipant>();
        services.AddScoped<IHelpdeskRetentionService, HelpdeskRetentionService>();
        services.AddScoped<IHelpdeskRetentionBatchService, HelpdeskRetentionBatchService>();
        return services;
    }
}
