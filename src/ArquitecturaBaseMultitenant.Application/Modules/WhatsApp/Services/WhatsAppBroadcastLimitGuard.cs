using System.Collections.Concurrent;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Cuenta, en esta copia, las vueltas seguidas en que Meta no dijo el tope de una difusión (KAN-109). Mientras no llega a
/// <see cref="FailedRunsBeforePause"/>, la difusión espera a la vuelta siguiente y las demás de la organización siguen; al
/// llegar, se pausa con el número no disponible. La cuenta vive en memoria: otra copia o un reinicio la empiezan de cero, y lo
/// peor que pasa es que la pausa llegue unas vueltas más tarde.
/// </summary>
internal sealed class WhatsAppBroadcastLimitGuard
{
    internal const int FailedRunsBeforePause = 3;

    // Una difusión que se cancela mientras falla no vuelve a pasar por acá: el tope no deja crecer la cuenta sin fin.
    private const int MaxTracked = 10_000;

    private readonly ConcurrentDictionary<Guid, int> _failures = new();

    /// <summary>Suma una vuelta fallida de la difusión y dice si ya hay que pausarla.</summary>
    internal bool FailedTooOften(Guid broadcastId)
    {
        if (_failures.Count >= MaxTracked) _failures.Clear();
        if (_failures.AddOrUpdate(broadcastId, 1, (_, failures) => failures + 1) < FailedRunsBeforePause) return false;
        _failures.TryRemove(broadcastId, out _);
        return true;
    }

    /// <summary>Meta respondió por la difusión: la cuenta vuelve a cero.</summary>
    internal void Forget(Guid broadcastId) => _failures.TryRemove(broadcastId, out _);
}
