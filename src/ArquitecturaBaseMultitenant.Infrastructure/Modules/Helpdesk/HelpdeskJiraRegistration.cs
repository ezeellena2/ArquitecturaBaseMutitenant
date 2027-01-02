using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Una sola llamada por paso, sin redirecciones, registros de URL, cookies ni reintentos de transporte.</summary>
internal static class HelpdeskJiraRegistration
{
    internal static void AddHelpdeskIncidentHttpSimulation(this IServiceCollection services,
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
    {
        ArgumentNullException.ThrowIfNull(respond);
        services.PostConfigure<HttpClientFactoryOptions>(nameof(HelpdeskPlatformJiraClient), options =>
            options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = new SimulationHandler(respond)));
        services.AddHelpdeskIncidents();
    }

    /// <summary>La salida real de las fallas, con la misma conexión de Plataforma que usan los pedidos.</summary>
    internal static void AddHelpdeskIncidents(this IServiceCollection services)
    {
        services.AddScoped<IHelpdeskPlatformIncidentClient, HelpdeskPlatformIncidentClient>();
        services.AddScoped<IHelpdeskOrganizationIncidentClient, HelpdeskPlatformIncidentClient>();
        services.AddHelpdeskIncidentSteps();
    }

    internal static void AddHelpdeskIncidentSteps(this IServiceCollection services)
    {
        services.AddScoped<HelpdeskIncidentAutomationReader>();
        services.AddHelpdeskIncidentStep();
        services.AddScoped<IHelpdeskIncidentAutomation, HelpdeskIncidentAutomationRunner>();
    }

    private sealed class SimulationHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            respond(request, ct);
    }

    internal static void AddHelpdeskJira(this IServiceCollection services)
    {
        services.AddTransient<IHelpdeskTicketClient>(provider => provider.GetRequiredService<HelpdeskPlatformJiraClient>());
        services.AddTransient<IHelpdeskConversationClient>(provider => provider.GetRequiredService<HelpdeskPlatformJiraClient>());
        services.AddTransient<IHelpdeskInterventionClient>(provider => provider.GetRequiredService<HelpdeskPlatformJiraClient>());
        services.AddTransient<IHelpdeskJiraOptionsClient>(provider => provider.GetRequiredService<HelpdeskPlatformJiraClient>());
        services.AddScoped<IHelpdeskJiraSelectionReader, HelpdeskJiraSelectionReader>();
        services.AddScoped<IHelpdeskClassificationIssueReader, HelpdeskClassificationIssueReader>();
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
