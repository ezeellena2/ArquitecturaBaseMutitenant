using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// Despertador de un solo paso al arrancar el host (enmienda 2026-12-08 a ADR 0076, KAN-472): reencola en RabbitMQ cualquier
/// trabajo pendiente o con lease vencido que hubiera quedado sin sobre tras una caída abrupta o un reinicio de todas las réplicas,
/// sin frenar el arranque. Un lock compartido evita que dos copias hagan la pasada al mismo tiempo.
/// </summary>
internal sealed partial class BackgroundWakeupBootstrap(
    IServiceScopeFactory scopes,
    DatabaseConnections connections,
    TimeProvider clock,
    ILogger<BackgroundWakeupBootstrap> logger) : IHostedService, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();
    private Task _run = Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Antes de atender pedidos: lo que se cree desde acá lo atiende esta copia y el rescate no lo toca.
        var startedAtUtc = clock.GetUtcNow().UtcDateTime;
        _run = Task.Run(() => RunOnceAsync(startedAtUtc, _stopping.Token), CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync();
        await _run.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    public void Dispose() => _stopping.Dispose();

    private async Task RunOnceAsync(DateTime startedAtUtc, CancellationToken cancellationToken)
    {
        try
        {
            var locks = new ScheduledJobLocks(connections.JobLocks);
            using var held = locks.TryAcquire(StartupRecoveryCoordinator.Id);
            if (held is null)
            {
                LogSkipped(logger);
                return;
            }

            using var lease = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken, locks.GetLeaseToken(StartupRecoveryCoordinator.Id));
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<StartupRecoveryCoordinator>()
                .ExecuteAsync(startedAtUtc, lease.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception)
        {
            ExceptionLog.Write(logger, nameof(BackgroundWakeupBootstrap), exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Startup safety net skipped: another replica is already running it.")]
    private static partial void LogSkipped(ILogger logger);
}
