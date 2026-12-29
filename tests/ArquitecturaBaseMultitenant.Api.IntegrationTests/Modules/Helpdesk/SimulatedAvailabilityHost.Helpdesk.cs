using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using Microsoft.AspNetCore.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>Incluye Soporte en el catálogo del servidor que contrasta el mantenimiento con OpenAPI, sin sincronizar con Jira.</summary>
public sealed partial class SimulatedAvailabilityHost
{
    static partial void InstallHelpdeskForAvailability(IWebHostBuilder builder) =>
        HelpdeskTestHost.Configure(builder, syncWorker: false);
}
