using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;

/// <summary>Cierra la reserva de un pedido dentro del ámbito de su organización, sin volver a clasificarlo.</summary>
public interface IHelpdeskClassificationSettlementStep
{
    /// <summary>True si quedó cerrada, false si falló y null si el costo todavía no está disponible.</summary>
    Task<bool?> ExecuteAsync(HelpdeskTicketTarget target, CancellationToken ct);
}
