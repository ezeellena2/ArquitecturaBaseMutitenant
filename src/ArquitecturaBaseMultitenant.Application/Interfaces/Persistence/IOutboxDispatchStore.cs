using ArquitecturaBaseMultitenant.Application.Models.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Reserva, devuelve y confirma filas dentro de la UoW del llamador; no recibe transporte ni descifra.</summary>
public interface IOutboxDispatchStore
{
    Task<OutboxDispatchClaim?> ClaimNextAsync(IReadOnlyCollection<string> channels, CancellationToken cancellationToken);
    /// <returns>El canal si se aplicó el resultado al lease actual; null si ya no corresponde.</returns>
    Task<string?> CompleteAsync(Guid messageId, Guid leaseId, OutboxDeliveryReceipt receipt, CancellationToken cancellationToken);
    /// <summary>Devuelve a pendiente una reserva que no llegó al transporte, sin gastar el intento.</summary>
    Task<bool> ReleaseAsync(Guid messageId, Guid leaseId, CancellationToken cancellationToken);
    /// <summary>
    /// El próximo instante futuro en que vence un mensaje de esos canales, o null si no hay ninguno programado. Lo ya vencido no
    /// cuenta: lo retoma la vuelta del despacho.
    /// </summary>
    Task<DateTime?> FindNextDueAtUtcAsync(IReadOnlyCollection<string> channels, CancellationToken cancellationToken);
}
