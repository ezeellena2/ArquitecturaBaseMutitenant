using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Incorpora la consulta por episodio y el avance del acuse en la organización activa.</summary>
internal static class HelpdeskNoticeRegistration
{
    internal static void AddHelpdeskNoticePersistence(this IServiceCollection services)
    {
        services.AddScoped<IHelpdeskNoticeReader, HelpdeskNoticeReader>();
        services.AddScoped<IHelpdeskNoticeSettingsRepository, HelpdeskNoticeSettingsRepository>();
        services.AddScoped<IHelpdeskNoticeDeliveryRepository, HelpdeskNoticeDeliveryRepository>();
        services.AddScoped<HelpdeskNoticeAudienceReader>();
        services.AddScoped<IHelpdeskNoticeAudienceReader>(sp => sp.GetRequiredService<HelpdeskNoticeAudienceReader>());
        services.AddSingleton<IChannelSender, HelpdeskNoticeSender>();
        services.AddSingleton<IServiceNoticeReply, HelpdeskNoticeSender>();
        services.AddScoped<IHelpdeskNoticeRepository, HelpdeskNoticeRepository>();
    }
}
