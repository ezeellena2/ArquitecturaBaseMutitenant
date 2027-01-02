using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>
/// Con el proveedor colgado, cada pedido ocupa un minuto uno de los dos lugares de la cola de Soporte y demora a todas las
/// organizaciones. Tras varias esperas vencidas seguidas se deja de consultar un rato y después prueba un solo pedido.
/// La cuenta es única, de Plataforma. El estado es de esta copia a propósito: cada una cuida sus propios lugares.
/// </summary>
internal sealed partial class PlatformClassificationOutageGuard(TimeProvider clock, ILogger<PlatformClassificationOutageGuard> logger)
{
    internal const int MaxTimeoutsInARow = 3;
    internal static readonly TimeSpan Pause = TimeSpan.FromMinutes(5);

    private readonly Lock gate = new();
    private int timeouts;
    private long pausedAt;

    /// <summary>False durante la pausa. Al terminar deja pasar a uno y los demás esperan su resultado u otra pausa.</summary>
    internal bool TryEnter()
    {
        lock (gate)
        {
            if (timeouts < MaxTimeoutsInARow) return true;
            if (clock.GetElapsedTime(pausedAt) < Pause) return false;
            pausedAt = clock.GetTimestamp();
            return true;
        }
    }

    /// <summary>Cualquier respuesta a tiempo, aunque sea un rechazo, corta la cuenta.</summary>
    internal void Record(bool timedOut)
    {
        bool paused;
        lock (gate)
        {
            timeouts = timedOut ? Math.Min(timeouts + 1, MaxTimeoutsInARow) : 0;
            paused = timeouts == MaxTimeoutsInARow;
            if (paused) pausedAt = clock.GetTimestamp();
        }

        if (paused) LogPaused(logger, MaxTimeoutsInARow, Pause.TotalMinutes);
    }

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Request classification paused for {Minutes} minutes after {Timeouts} provider timeouts in a row")]
    private static partial void LogPaused(ILogger logger, int timeouts, double minutes);
}
