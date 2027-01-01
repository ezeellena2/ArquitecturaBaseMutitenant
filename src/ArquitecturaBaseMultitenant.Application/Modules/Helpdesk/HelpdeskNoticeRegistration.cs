using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;

/// <summary>Con Soporte instalado, la campana de los participantes queda separada de las demoras de Plataforma.</summary>
internal static class HelpdeskNoticeRegistration
{
    internal static void AddHelpdeskNotices(this IServiceCollection services)
    {
        services.AddScoped<HelpdeskSeenReceiptPolicy>();
        services.AddScoped<HelpdeskNoticeIssuer>();
        services.AddScoped<IHelpdeskNoticePolicy, HelpdeskNoticePolicy>();
        services.AddScoped<IHelpdeskNoticeSettingsService, HelpdeskNoticeSettingsService>();
        services.AddScoped<IHelpdeskSeenService, HelpdeskSeenService>();
        services.AddScoped<INotificationSource, HelpdeskNotificationSource>();
    }
}
