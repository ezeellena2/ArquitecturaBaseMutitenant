using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Infrastructure.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>Composición explícita de la clasificación con la ruta y el máximo de salida autorizados.
/// Sin esos datos se conserva el clasificador apagado del contenedor aislado.</summary>
internal static class OpenRouterClassificationRegistration
{
    internal static void AddOpenRouterClassificationTransport(this IServiceCollection services, string? model,
        string? provider, int? maxTokens)
    {
        if (string.IsNullOrWhiteSpace(model) || string.IsNullOrWhiteSpace(provider) || maxTokens is not > 0) return;

        services.AddSingleton(new OpenRouterClassificationRoute(model, provider, maxTokens.Value));
        services.AddOpenRouterClassificationTransport();
    }

    /// <summary>La aplicación instalada aporta la ruta y la tarifa. La clave se lee de la conexión recién al enviar.</summary>
    internal static void AddOpenRouterClassificationTransport(this IServiceCollection services)
    {
        services.AddExternalHttpClient(nameof(OpenRouterClassificationTransport), ExternalHttpProfile.ProviderApi)
            .ConfigurePrimaryHttpMessageHandler(static (handler, _) =>
            {
                if (handler is not SocketsHttpHandler sockets || sockets.AllowAutoRedirect)
                    throw new InvalidOperationException("Classification requires the provider transport without redirects.");
                sockets.UseCookies = false;
            })
            .AddTypedClient<IPlatformClassificationTransport>(static (http, scope) =>
            {
                var route = scope.GetRequiredService<OpenRouterClassificationRoute>();
                return new OpenRouterClassificationTransport(http, scope.GetRequiredService<IOpenRouterConnectionRepository>(),
                    scope.GetRequiredService<IPayloadProtector>(), scope.GetRequiredService<TimeProvider>(),
                    route.Model, route.Provider, route.MaxTokens,
                    scope.GetRequiredService<ILogger<OpenRouterClassificationTransport>>(),
                    scope.GetService<OpenRouterClassificationTariff>(), scope.GetService<IPlatformClassificationOfferService>());
            });
        services.AddScoped<IRequestClassifier, PlatformRequestClassifier>();
    }
}
