using ArquitecturaBaseMultitenant.Infrastructure.Queues;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// Si el transporte se cae, el host se detiene y se libera solo; quien lo aloja (por ejemplo la
/// fábrica de pruebas) puede volver a detenerlo después. El segundo cierre no debe fallar.
/// </summary>
public sealed class DispatchHostShutdownTests
{
    [Fact]
    public async Task Stopping_after_the_host_was_disposed_does_not_throw()
    {
        var host = CreateHost();
        await host.StopAsync(TestContext.Current.CancellationToken);
        host.Dispose();

        await host.StopAsync(TestContext.Current.CancellationToken);
        host.Dispose();
    }

    [Fact]
    public async Task Concurrent_stop_and_dispose_do_not_throw()
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var host = CreateHost();
            await Task.WhenAll(
                Task.Run(() => host.StopAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken),
                Task.Run(host.Dispose, TestContext.Current.CancellationToken));
        }
    }

    // StopAsync y Dispose no usan las dependencias: sin StartAsync no hay transporte que cerrar.
    private static DispatchHost CreateHost() =>
        new(null!, null!, null!, null!, null!, null!, null!, null!, null!, null!, null!);
}
