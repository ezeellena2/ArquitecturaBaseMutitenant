using ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;
using Microsoft.AspNetCore.Hosting;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>Incluye la cola de Soporte en la prueba del cambio de transporte con un consumidor de prueba.</summary>
public sealed partial class DispatchCutoverTests
{
    static partial void AddHelpdeskFamily(ref int families) => families++;

    static partial void EnableHelpdeskListener(IWebHostBuilder builder) =>
        HelpdeskTestHost.Configure(builder, syncWorker: true);
}
