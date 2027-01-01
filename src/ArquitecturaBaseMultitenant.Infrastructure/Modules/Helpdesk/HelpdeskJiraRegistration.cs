using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Una sola llamada por paso, sin redirecciones, registros de URL, cookies ni reintentos de transporte.</summary>
internal static class HelpdeskJiraRegistration
{
    internal static void AddHelpdeskJira(this IServiceCollection services)
    {
        services.AddTransient<IHelpdeskTicketClient>(provider => provider.GetRequiredService<HelpdeskPlatformJiraClient>());
        services.AddTransient<IHelpdeskConversationClient>(provider => provider.GetRequiredService<HelpdeskPlatformJiraClient>());
        services.AddTransient<IHelpdeskInterventionClient>(provider => provider.GetRequiredService<HelpdeskPlatformJiraClient>());
        services.AddExternalHttpClient<HelpdeskPlatformJiraClient>(ExternalHttpProfile.ProviderApi,
            client =>
            {
                client.Timeout = TimeSpan.FromSeconds(15);
                client.MaxResponseContentBufferSize = 1024 * 1024;
            })
            .ConfigurePrimaryHttpMessageHandler(static (handler, _) =>
            {
                if (handler is SocketsHttpHandler sockets) sockets.UseCookies = false;
            });
    }
}
