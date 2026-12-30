using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>Transporte para la prueba administrativa de OpenRouter sin depender de módulos opcionales.</summary>
internal static class OpenRouterAccountRegistration
{
    internal static void AddOpenRouterAccountClient(this IServiceCollection services) =>
        services.AddExternalHttpClient<IOpenRouterAccountClient, OpenRouterAccountClient>(ExternalHttpProfile.ProviderApi)
            .ConfigurePrimaryHttpMessageHandler(static (handler, _) =>
            {
                // El perfil común usa SocketsHttpHandler. Si cambia, no aceptar cookies por omisión.
                if (handler is not SocketsHttpHandler sockets)
                    throw new InvalidOperationException("OpenRouter requires the shared sockets transport.");
                sockets.UseCookies = false;
            });
}
