using ArquitecturaBaseMultitenant.Domain.Authentication;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// KAN-739: las sesiones de navegador cerradas con «Salir». Salir y crear una autorización toman el mismo lock de la sesión,
/// así que una autorización en curso termina antes del cierre (y el cierre la revoca) o ve el cierre y no se crea.
/// </summary>
public interface IClosedBrowserSessionRepository
{
    /// <summary>Serializa, entre copias de la Api, el cierre y las autorizaciones de esa sesión hasta el fin de la transacción.</summary>
    Task LockAsync(string sessionIdHash, CancellationToken cancellationToken);

    /// <summary>
    /// Si la sesión está cerrada. Dentro de una transacción va después de <see cref="LockAsync"/>; la validación de la cookie
    /// del navegador lo consulta sin transacción en cada pedido, antes de renovarla.
    /// </summary>
    Task<bool> IsClosedAsync(string sessionIdHash, CancellationToken cancellationToken);

    void Add(ClosedBrowserSession session);

    /// <summary>Borra un lote de cierres cuya última cookie ya venció y devuelve cuántos; menos que el lote, ya no quedan.</summary>
    Task<int> DeleteExpiredAsync(DateTime nowUtc, int batchSize, CancellationToken cancellationToken);
}
