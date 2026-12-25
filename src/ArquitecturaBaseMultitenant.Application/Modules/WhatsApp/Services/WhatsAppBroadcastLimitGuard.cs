using System.Collections.Concurrent;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Lo que esta copia recuerda del tope diario de Meta:
/// <list type="bullet">
/// <item>las vueltas seguidas en que Meta no dijo el tope de una difusión (KAN-109). Mientras no llega a
/// <see cref="FailedRunsBeforePause"/>, la difusión espera a la vuelta siguiente y las demás de la organización siguen; al
/// llegar, se pausa con el número no disponible;</item>
/// <item>el último tope que dijo de cada número. Con el cupo lleno, preguntárselo en cada vuelta no cambia nada: se vuelve a
/// preguntar cuando se libera un lugar o después de <see cref="LimitMemory"/>, porque Meta lo pudo haber subido.</item>
/// </list>
/// Vive en memoria: otra copia o un reinicio empiezan de cero, y lo peor que pasa es que la pausa llegue unas vueltas más tarde
/// o que se pregunte una vez más. Cuántos salen se decide siempre con el tope recién pedido y el cupo de la base.
/// </summary>
internal sealed class WhatsAppBroadcastLimitGuard
{
    internal const int FailedRunsBeforePause = 3;

    /// <summary>Cuánto vale la última respuesta de Meta con el cupo lleno.</summary>
    internal static readonly TimeSpan LimitMemory = TimeSpan.FromHours(1);

    // Una difusión que se cancela mientras falla no vuelve a pasar por acá: el tope no deja crecer la cuenta sin fin.
    private const int MaxTracked = 10_000;

    private readonly ConcurrentDictionary<Guid, int> _failures = new();
    private readonly ConcurrentDictionary<Guid, (int Max, DateTime ToldAtUtc)> _limits = new();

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

    /// <summary>El tope que dijo Meta de ese número hace menos de <see cref="LimitMemory"/>, o null.</summary>
    internal int? RecentLimit(Guid channelId, DateTime nowUtc) =>
        _limits.TryGetValue(channelId, out var told) && nowUtc - told.ToldAtUtc < LimitMemory ? told.Max : null;

    /// <summary>Lo que acaba de decir Meta de ese número; sin tope no hay nada que recordar.</summary>
    internal void Remember(Guid channelId, int? limit, DateTime nowUtc)
    {
        if (limit is not { } max)
        {
            _limits.TryRemove(channelId, out _);
            return;
        }
        if (_limits.Count >= MaxTracked) _limits.Clear();
        _limits[channelId] = (max, nowUtc);
    }
}
