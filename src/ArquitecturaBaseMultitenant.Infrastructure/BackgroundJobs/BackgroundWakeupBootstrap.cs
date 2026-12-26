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
/// sin frenar el arranque. Hace lo mismo una hora después, por lo que dejó la versión anterior, y cuando RabbitMQ vuelve después de un
/// corte, por si perdió una cola. Un lock compartido evita que dos copias hagan la pasada al mismo tiempo.
/// </summary>
internal sealed partial class BackgroundWakeupBootstrap(
    IServiceScopeFactory scopes,
    DatabaseConnections connections,
    TimeProvider clock,
    ILogger<BackgroundWakeupBootstrap> logger) : IHostedService, IDisposable
{
    /// <summary>Lo que se espera después de reconectar: primero llega lo que la cola conservó, y varias colas vuelven juntas.</summary>
    internal static readonly TimeSpan ReconnectionDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Lo que puede seguir atendiendo la versión anterior durante un despliegue. Lo que ella deja no tiene señal, así que se mira una vez
    /// más cuando ya no queda ninguna de sus copias (ADR 0060).
    /// </summary>
    internal static readonly TimeSpan PreviousVersionMargin = TimeSpan.FromHours(1);

    private readonly CancellationTokenSource _stopping = new();
    private Task _run = Task.CompletedTask;
    private Task _recovery = Task.CompletedTask;
    private int _recovering;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Antes de atender pedidos: lo que se cree desde acá lo atiende esta copia y el rescate no lo toca.
        var startedAtUtc = clock.GetUtcNow().UtcDateTime;
        _run = Task.Run(async () =>
        {
            await RunOnceAsync(startedAtUtc, _stopping.Token);
            await Task.Delay(PreviousVersionMargin, clock, _stopping.Token);
            await RunOnceAsync(startedAtUtc: null, _stopping.Token);
        }, CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync();
        await Task.WhenAll(_run, _recovery).WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>
    /// Se llama por cada suscripción que vuelve. Varias juntas piden una sola pasada, y cada participante aplica su antigüedad mínima: lo
    /// que sigue en una cola sana no se vuelve a avisar.
    /// </summary>
    internal void RecoverAfterReconnection()
    {
        if (_stopping.IsCancellationRequested || Interlocked.Exchange(ref _recovering, 1) == 1) return;
        _recovery = Task.Run(async () =>
        {
            await Task.Delay(ReconnectionDelay, clock, _stopping.Token);
            Interlocked.Exchange(ref _recovering, 0);
            await RunOnceAsync(startedAtUtc: null, _stopping.Token);
        }, CancellationToken.None);
    }

    public void Dispose() => _stopping.Dispose();

    private async Task RunOnceAsync(DateTime? startedAtUtc, CancellationToken cancellationToken)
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
