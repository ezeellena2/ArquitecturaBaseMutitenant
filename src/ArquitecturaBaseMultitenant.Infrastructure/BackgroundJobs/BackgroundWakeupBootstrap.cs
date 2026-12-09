using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Despertador de un solo paso al arrancar el host (enmienda 2026-12-08 a ADR 0076, KAN-472): reencola en Wolverine cualquier
/// trabajo pendiente o con lease vencido que hubiera quedado sin sobre tras una caída abrupta o un reinicio de todas las réplicas,
/// sin ningún bucle periódico propio.
/// </summary>
internal sealed class BackgroundWakeupBootstrap(IServiceScopeFactory scopes) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<BackgroundSafetyNetJob>()
            .ExecuteAsync(isStartup: true, cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
