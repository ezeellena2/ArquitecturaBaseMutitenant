using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>Transportes administrativos de OpenRouter: probar la clave y leer un costo. No dependen de módulos opcionales.</summary>
internal static class OpenRouterAccountRegistration
{
    // Una lectura administrativa. Con la cuenta colgada, el plazo común de HttpClient frenaría la tarea diaria.
    internal static readonly TimeSpan ReceiptTimeout = TimeSpan.FromSeconds(15);

    internal static void AddOpenRouterAccountClient(this IServiceCollection services)
    {
        services.AddExternalHttpClient<IOpenRouterAccountClient, OpenRouterAccountClient>(ExternalHttpProfile.ProviderApi)
            .ConfigurePrimaryHttpMessageHandler(static (handler, _) => WithoutCookies(handler));
        services.AddExternalHttpClient<IOpenRouterReceiptClient, OpenRouterReceiptClient>(ExternalHttpProfile.ProviderApi,
            static http => http.Timeout = ReceiptTimeout)
            .ConfigurePrimaryHttpMessageHandler(static (handler, _) => WithoutCookies(handler));
    }

    // El perfil común usa SocketsHttpHandler. Si cambia, no aceptar cookies por omisión.
    private static void WithoutCookies(HttpMessageHandler handler)
    {
        if (handler is not SocketsHttpHandler sockets)
            throw new InvalidOperationException("OpenRouter requires the shared sockets transport.");
        sockets.UseCookies = false;
    }
}
