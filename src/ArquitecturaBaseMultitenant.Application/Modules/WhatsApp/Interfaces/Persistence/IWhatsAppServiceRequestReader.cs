using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;

/// <summary>
/// Relee sin caché la reserva del outbox, su entrada procesada y su conversación de Plataforma.
/// Exige el mismo número conectado, Consultas y opción disponibles, sin operador ni equipo y ventana vigente.
/// Comprueba el vínculo telefónico original. Solo una orientación sin cuenta admite contacto sin verificar.
/// </summary>
public interface IWhatsAppServiceRequestReader
{
    Task<WhatsAppServiceRequestRouteRow?> ReadAsync(ServiceRequestReplyKey key, Guid outboxId, CancellationToken ct);
}
