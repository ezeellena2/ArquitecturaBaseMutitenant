using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Reserva, devuelve y confirma filas dentro de la UoW del llamador; no recibe transporte ni descifra.</summary>
public interface IOutboxDispatchStore
{
    Task<OutboxDispatchClaim?> ClaimNextAsync(IReadOnlyCollection<string> channels, CancellationToken cancellationToken);
    /// <summary>Comprueba en una sola lectura si existe alguna fila sin lease cuyo plazo ya venció para esos canales.</summary>
    Task<bool> HasExpiredAsync(IReadOnlyCollection<string> channels, CancellationToken cancellationToken);
    /// <summary>Marca en bloque un lote de filas sin lease vencidas como <c>Failed</c> con <c>Outbox.Delivery.Expired</c>.</summary>
    Task<IReadOnlyList<OutboxExpiredMessage>> ExpireNextBatchAsync(IReadOnlyCollection<string> channels, CancellationToken cancellationToken);
    /// <returns>El canal si se aplicó el resultado al lease actual; null si ya no corresponde.</returns>
    Task<string?> CompleteAsync(Guid messageId, Guid leaseId, OutboxDeliveryReceipt receipt, CancellationToken cancellationToken);
    /// <summary>Devuelve a pendiente una reserva que no llegó al transporte, sin gastar el intento.</summary>
    Task<bool> ReleaseAsync(Guid messageId, Guid leaseId, CancellationToken cancellationToken);
    /// <summary>
    /// El primer vencimiento posterior a <paramref name="afterUtc"/> (el comienzo de la vuelta del despacho) de un mensaje de esos
    /// canales, o null si no hay ninguno. Una reserva ya vencida al comenzar que sigue sin conciliar
    /// requiere reentrega de la señal con el presupuesto del transporte.
    /// </summary>
    /// <exception cref="TimeoutException">Quedó una reserva vencida después del drenaje.</exception>
    Task<DateTime?> FindNextDueAtUtcAsync(IReadOnlyCollection<string> channels, DateTime afterUtc, CancellationToken cancellationToken);
    /// <summary>Comprueba en una sola consulta de lectura si existe alguna fila vencida y reclamable para esos canales.</summary>
    Task<bool> HasDueAsync(IReadOnlyCollection<string> channels, CancellationToken cancellationToken);
}
