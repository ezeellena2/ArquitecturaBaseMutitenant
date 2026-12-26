using System.Threading.Channels;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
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
/// corte, por si perdió una cola. Con la base caída insiste hasta que una pasada termine. Un lock compartido evita que dos copias la hagan
/// al mismo tiempo.
/// </summary>
internal sealed partial class BackgroundWakeupBootstrap(
    IServiceScopeFactory scopes,
    DatabaseConnections connections,
    TimeProvider clock,
    ILogger<BackgroundWakeupBootstrap> logger) : IHostedService, IDisposable
{
    /// <summary>
    /// Lo que se espera después de reconectar: primero llega lo que la cola conservó, y varias colas vuelven juntas. Es también la primera
    /// espera después de una pasada que la base cortó.
    /// </summary>
    internal static readonly TimeSpan ReconnectionDelay = TimeSpan.FromSeconds(30);

    /// <summary>Hasta dónde se duplica esa espera, para no cargar una base que no se recupera.</summary>
    private static readonly TimeSpan LongestDelay = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Lo que puede seguir atendiendo la versión anterior durante un despliegue. Lo que ella deja no tiene señal, así que se mira una vez
    /// más cuando ya no queda ninguna de sus copias (ADR 0060).
    /// </summary>
    internal static readonly TimeSpan PreviousVersionMargin = TimeSpan.FromHours(1);

    private readonly CancellationTokenSource _stopping = new();
    // Varias suscripciones vuelven juntas y alcanza con una pasada. La que vuelve mientras corre una pide otra.
    private readonly Channel<bool> _reconnections = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });
    private long _reconnectedAtTicks;
    private Task _reconnection = Task.CompletedTask;

    private enum Outcome
    {
        Done,
        TakenByAnother,
        Interrupted,
    }

    /// <summary>Termina cuando ya no queda ninguna de las dos pasadas del arranque.</summary>
    internal Task StartupPasses { get; private set; } = Task.CompletedTask;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // Antes de atender pedidos: lo que se cree desde acá lo atiende esta copia y el rescate no lo toca.
        var startedAtUtc = clock.GetUtcNow().UtcDateTime;
        StartupPasses = Task.Run(async () =>
        {
            await RecoverAsync(startedAtUtc);
            await Task.Delay(PreviousVersionMargin, clock, _stopping.Token);
            await RecoverAsync(startedAtUtc: null);
        }, CancellationToken.None);
        _reconnection = Task.Run(RecoverReconnectionsAsync, CancellationToken.None);
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        await _stopping.CancelAsync();
        await Task.WhenAll(StartupPasses, _reconnection).WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>Se llama por cada suscripción que vuelve: lo publicado hasta ahora pudo perderse con la cola.</summary>
    internal void RecoverAfterReconnection()
    {
        Interlocked.Exchange(ref _reconnectedAtTicks, clock.GetUtcNow().UtcTicks);
        _reconnections.Writer.TryWrite(true);
    }

    public void Dispose() => _stopping.Dispose();

    // La que hace otra copia sirve también para esta: las dos arrancaron o llevan una hora.
    private async Task RecoverAsync(DateTime? startedAtUtc)
    {
        for (var wait = ReconnectionDelay; await TryRecoverAsync(startedAtUtc) == Outcome.Interrupted; wait = Longer(wait))
            await Task.Delay(wait, clock, _stopping.Token);
    }

    // La que otra copia tiene en curso pudo mirar antes de que se perdiera la cola: esta espera y hace la suya.
    private async Task RecoverReconnectionsAsync()
    {
        while (await _reconnections.Reader.WaitToReadAsync(_stopping.Token))
        {
            var wait = ReconnectionDelay;
            do
            {
                await Task.Delay(wait, clock, _stopping.Token);
                wait = Longer(wait);
                // Las que volvieron durante la espera quedan cubiertas por esta pasada.
                while (_reconnections.Reader.TryRead(out _)) { }
            }
            while (await TryRecoverAsync(new DateTime(Interlocked.Read(ref _reconnectedAtTicks), DateTimeKind.Utc)) != Outcome.Done);
        }
    }

    private static TimeSpan Longer(TimeSpan wait) => wait * 2 < LongestDelay ? wait * 2 : LongestDelay;

    private async Task<Outcome> TryRecoverAsync(DateTime? startedAtUtc)
    {
        try
        {
            var locks = new ScheduledJobLocks(connections.JobLocks);
            using var held = locks.TryAcquire(StartupRecoveryCoordinator.Id);
            if (held is null)
            {
                LogSkipped(logger);
                return Outcome.TakenByAnother;
            }

            var lease = locks.GetLeaseToken(StartupRecoveryCoordinator.Id);
            using var running = CancellationTokenSource.CreateLinkedTokenSource(_stopping.Token, lease);
            await using var scope = scopes.CreateAsyncScope();
            var finished = await scope.ServiceProvider.GetRequiredService<StartupRecoveryCoordinator>()
                .ExecuteAsync(startedAtUtc, running.Token);
            return finished ? Outcome.Done : Outcome.Interrupted;
        }
        catch (OperationCanceledException) when (_stopping.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            // También cuando la base suelta el lock a mitad de camino.
            ExceptionLog.Write(logger, nameof(BackgroundWakeupBootstrap), exception);
            return exception is OperationCanceledException || DatabaseFailure.IsTransient(exception)
                ? Outcome.Interrupted
                : Outcome.Done;
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Startup safety net skipped: another replica is already running it.")]
    private static partial void LogSkipped(ILogger logger);
}
