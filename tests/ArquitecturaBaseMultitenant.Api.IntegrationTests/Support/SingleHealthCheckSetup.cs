using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Deja en <c>/health</c> solo la sonda que mide la prueba. La respuesta junta el estado de todas, y la de RabbitMQ da Degraded
/// hasta que la copia recién levantada termina de conectarse: quien prueba otra sonda y espera «Healthy» dependería de cuánto
/// tarda esa conexión. La caída y la recuperación del broker tienen su propia prueba en <c>DispatchHealthTests</c>.
/// </summary>
internal static class SingleHealthCheckSetup
{
    internal static IServiceCollection KeepOnlyHealthCheck(this IServiceCollection services, string name) =>
        services.PostConfigure<HealthCheckServiceOptions>(options =>
        {
            var measured = options.Registrations.Single(registration => registration.Name == name);
            options.Registrations.Clear();
            options.Registrations.Add(measured);
        });
}
