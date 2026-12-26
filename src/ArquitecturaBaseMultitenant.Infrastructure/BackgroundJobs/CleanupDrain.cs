using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>Una limpieza que todavía tiene lotes: cada llamada hace uno y dice si queda más.</summary>
internal delegate Task<bool> CleanupLane(CancellationToken cancellationToken);

/// <summary>
/// El único lugar donde un trabajo por reloj vacía algo de a lotes (KAN-711): tiene un presupuesto de tiempo por vuelta, así
/// una primera corrida sobre una base con historia, o varios días sin correr, no ocupan horas uno de los lugares de Hangfire.
/// Lo que no entra queda para la vuelta siguiente. Los lotes se reparten de a uno por carril (una organización o una clase de
/// dato), de modo que un carril con mucho atraso no deja sin turno a los demás, y cada carril hace siempre su primer lote.
/// Ningún lote se corta a la mitad: el presupuesto se mira entre lotes.
/// </summary>
internal static partial class CleanupDrain
{
    public static readonly TimeSpan Budget = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Devuelve falso si cortó por tiempo con trabajo pendiente. Con <paramref name="onFailure"/>, un carril que falla se informa
    /// y deja de pedirse, y los demás siguen; sin él, la falla se propaga y la corrida queda fallida. La cancelación pedida se
    /// propaga siempre.
    /// </summary>
    public static async Task<bool> RunAsync(
        TimeProvider clock,
        IReadOnlyCollection<CleanupLane> lanes,
        CancellationToken cancellationToken,
        Action<Exception>? onFailure = null, TimeSpan? budget = null)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(lanes);

        var started = clock.GetTimestamp();
        var pending = lanes.ToList();
        for (var firstPass = true; pending.Count > 0; firstPass = false)
        {
            var remaining = new List<CleanupLane>(pending.Count);
            foreach (var lane in pending)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!firstPass && clock.GetElapsedTime(started) >= (budget ?? Budget)) return false;
                try
                {
                    if (await lane(cancellationToken)) remaining.Add(lane);
                }
                catch (Exception exception) when (onFailure is not null
                    && (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested))
                {
                    onFailure(exception);
                }
            }

            pending = remaining;
        }

        return true;
    }

    /// <summary>
    /// Como <see cref="RunAsync"/>, pero ninguna falla queda tapada: los demás carriles terminan y recién ahí se propaga la primera,
    /// así la corrida figura fallida en el tablero. Las siguientes van a <paramref name="onFailure"/>, y también la primera si la
    /// corrida se cancela, porque entonces lo que se propaga es la cancelación. Devuelve falso si cortó por tiempo.
    /// </summary>
    public static async Task<bool> RunAllAsync(
        TimeProvider clock,
        IReadOnlyCollection<CleanupLane> lanes,
        Action<Exception> onFailure,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(onFailure);
        ExceptionDispatchInfo? first = null;
        var finished = false;
        try
        {
            finished = await RunAsync(clock, lanes, cancellationToken, exception =>
            {
                if (first is null) first = ExceptionDispatchInfo.Capture(exception);
                else onFailure(exception);
            });
        }
        catch (OperationCanceledException) when (first is not null)
        {
            onFailure(first.SourceException);
            throw;
        }

        first?.Throw();
        return finished;
    }

    /// <summary>
    /// Para quien no lleva otra cuenta de lo pendiente. Con una pasada por día, lo que no entró espera hasta mañana: si se repite, el
    /// trabajo no da abasto.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Cleanup {Job} ran out of time and left work for its next run")]
    public static partial void LogUnfinished(ILogger logger, string job);
}
